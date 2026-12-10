use crate::config::{IslandConfigData, CURRENT_VERSION_STR, DEFAULT_GITHUB_REPO};
use crate::win32::to_wide;
use sha2::{Digest, Sha256};
use std::fs::File;
use std::io::Write;
use std::process::Command;
use std::sync::atomic::{AtomicBool, AtomicI32, Ordering};
use std::sync::{Arc, Mutex};
use windows::core::PCWSTR;
use windows::Win32::Networking::WinHttp::{
    WinHttpCloseHandle, WinHttpConnect, WinHttpOpen, WinHttpOpenRequest, WinHttpQueryDataAvailable,
    WinHttpQueryHeaders, WinHttpReadData, WinHttpReceiveResponse, WinHttpSendRequest,
    WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, WINHTTP_FLAG_SECURE, WINHTTP_QUERY_CONTENT_LENGTH,
    WINHTTP_QUERY_FLAG_NUMBER, WINHTTP_QUERY_STATUS_CODE,
};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum UpdateCheckState {
    Idle,
    Checking,
    UpToDate,
    Available,
    NoReleases,
    Error,
    Downloading,
    Installing,
}

#[derive(Debug, Clone)]
pub struct UpdateSnapshot {
    pub state: UpdateCheckState,
    pub current_version: String,
    pub latest_version: String,
    pub release_notes: String,
    pub download_url: String,
    pub expected_sha256: String,
    pub release_page_url: String,
    pub repo_slug: String,
    pub status_text: String,
    pub error_text: String,
    pub download_progress: i32,
    pub dismissed_for_session: bool,
}

impl Default for UpdateSnapshot {
    fn default() -> Self {
        Self {
            state: UpdateCheckState::Idle,
            current_version: CURRENT_VERSION_STR.to_string(),
            latest_version: String::new(),
            release_notes: String::new(),
            download_url: String::new(),
            expected_sha256: String::new(),
            release_page_url: format!("https://github.com/{}/tree/main/release", DEFAULT_GITHUB_REPO),
            repo_slug: DEFAULT_GITHUB_REPO.to_string(),
            status_text: String::new(),
            error_text: String::new(),
            download_progress: 0,
            dismissed_for_session: false,
        }
    }
}

pub struct UpdateManager {
    inner: Mutex<UpdateSnapshot>,
    checking: AtomicBool,
    downloading: AtomicBool,
    progress_atomic: AtomicI32,
}

impl UpdateManager {
    pub fn new() -> Arc<Self> {
        Arc::new(Self {
            inner: Mutex::new(UpdateSnapshot::default()),
            checking: AtomicBool::new(false),
            downloading: AtomicBool::new(false),
            progress_atomic: AtomicI32::new(0),
        })
    }

    pub fn snapshot(&self) -> UpdateSnapshot {
        let mut s = self.inner.lock().unwrap().clone();
        s.download_progress = self.progress_atomic.load(Ordering::Relaxed);
        s
    }

    pub fn dismiss_for_session(&self) {
        if let Ok(mut g) = self.inner.lock() {
            g.dismissed_for_session = true;
        }
    }

    pub fn parse_version(raw: &str) -> Option<(u32, u32, u32)> {
        let clean = raw.trim().trim_start_matches(['v', 'V']);
        let parts: Vec<&str> = clean.split('.').collect();
        if parts.len() < 2 {
            return None;
        }
        let a = parts[0].parse::<u32>().ok()?;
        let b = parts[1].parse::<u32>().ok()?;
        let c = parts
            .get(2)
            .and_then(|s| s.split(|ch: char| !ch.is_ascii_digit()).next())
            .and_then(|s| s.parse::<u32>().ok())
            .unwrap_or(0);
        Some((a, b, c))
    }

    pub fn check_for_updates_async(
        self: &Arc<Self>,
        cfg: IslandConfigData,
        manual: bool,
        on_change: impl Fn() + Send + 'static,
    ) {
        if self.checking.swap(true, Ordering::SeqCst) {
            return;
        }
        {
            let mut g = self.inner.lock().unwrap();
            g.state = UpdateCheckState::Checking;
            g.status_text = "Проверка обновлений...".to_string();
            g.error_text.clear();
        }
        on_change();

        let me = Arc::clone(self);
        std::thread::spawn(move || {
            me.check_core(&cfg, manual);
            me.checking.store(false, Ordering::SeqCst);
            on_change();
        });
    }

    fn check_core(&self, cfg: &IslandConfigData, manual: bool) {
        let repo = if cfg.github_repo.contains('/') {
            cfg.github_repo.trim().to_string()
        } else {
            DEFAULT_GITHUB_REPO.to_string()
        };
        let rel_page = format!("https://github.com/{}/tree/main/release", repo);

        // 1) Resolve exact HEAD commit SHA via GitHub Git Ref API to bypass Fastly 5-minute CDN cache
        let mut resolved_ref = "main".to_string();
        if let Ok(ref_body) = winhttp_get_bytes(
            "api.github.com",
            &format!("/repos/{}/git/ref/heads/main", repo),
        ) {
            if let Ok(val) = serde_json::from_slice::<serde_json::Value>(&ref_body) {
                if let Some(sha) = val
                    .get("object")
                    .and_then(|o| o.get("sha"))
                    .and_then(|s| s.as_str())
                {
                    if sha.len() == 40 {
                        resolved_ref = sha.to_string();
                    }
                }
            }
        }

        // 2) Fetch commit-pinned release/version.json
        let manifest_path = format!("/{}/{}/release/version.json", repo, resolved_ref);
        let raw = match winhttp_get_bytes("raw.githubusercontent.com", &manifest_path) {
            Ok(b) => b,
            Err(e) => {
                let mut g = self.inner.lock().unwrap();
                g.state = UpdateCheckState::Error;
                g.error_text = format!("Нет соединения с GitHub: {}", e);
                g.status_text = "Ошибка проверки".to_string();
                g.repo_slug = repo;
                g.release_page_url = rel_page;
                return;
            }
        };

        let txt = String::from_utf8_lossy(&raw).trim_start_matches('\u{feff}').to_string();
        let val: serde_json::Value = match serde_json::from_str(&txt) {
            Ok(v) => v,
            Err(_) => {
                let mut g = self.inner.lock().unwrap();
                g.state = UpdateCheckState::Error;
                g.error_text = "Некорректный формат release/version.json.".to_string();
                return;
            }
        };

        let tag_raw = val
            .get("version")
            .or_else(|| val.get("tag_name"))
            .and_then(|s| s.as_str())
            .unwrap_or("")
            .trim()
            .trim_start_matches(['v', 'V'])
            .to_string();

        let (Some(v_new), Some(v_cur)) = (
            Self::parse_version(&tag_raw),
            Self::parse_version(CURRENT_VERSION_STR),
        ) else {
            let mut g = self.inner.lock().unwrap();
            g.state = UpdateCheckState::Error;
            g.error_text = format!("Не удалось разобрать версию: {}", tag_raw);
            return;
        };

        let changelog = val
            .get("changelog")
            .or_else(|| val.get("notes"))
            .and_then(|s| s.as_str())
            .unwrap_or("")
            .to_string();
        let sha = val
            .get("sha256")
            .and_then(|s| s.as_str())
            .unwrap_or("")
            .trim()
            .to_lowercase();
        let mut dl_url = val
            .get("download_url")
            .and_then(|s| s.as_str())
            .unwrap_or("")
            .trim()
            .to_string();
        if dl_url.is_empty() {
            dl_url = format!(
                "https://raw.githubusercontent.com/{}/{}/release/DynamicIslandWin_Setup.exe",
                repo, resolved_ref
            );
        } else if resolved_ref != "main" {
            let main_pref = format!("https://raw.githubusercontent.com/{}/main/", repo);
            if dl_url.starts_with(&main_pref) {
                dl_url = format!(
                    "https://raw.githubusercontent.com/{}/{}/{}",
                    repo,
                    resolved_ref,
                    &dl_url[main_pref.len()..]
                );
            }
        }

        let mut g = self.inner.lock().unwrap();
        g.repo_slug = repo;
        g.release_page_url = rel_page;
        g.latest_version = tag_raw.clone();

        if v_new > v_cur {
            if !manual && cfg.skipped_version.eq_ignore_ascii_case(&tag_raw) {
                g.state = UpdateCheckState::UpToDate;
                g.status_text = format!("v{} (Пропущена v{})", CURRENT_VERSION_STR, tag_raw);
                return;
            }
            g.release_notes = changelog;
            g.download_url = dl_url;
            g.expected_sha256 = sha;
            if manual {
                g.dismissed_for_session = false;
            }
            g.status_text = format!("Доступна v{}!", tag_raw);
            g.state = UpdateCheckState::Available;
        } else {
            g.status_text = format!("Установлена актуальная v{}", CURRENT_VERSION_STR);
            g.state = UpdateCheckState::UpToDate;
        }
    }

    pub fn start_download_and_apply_async(
        self: &Arc<Self>,
        on_change: impl Fn() + Send + Sync + 'static,
    ) {
        if self.downloading.swap(true, Ordering::SeqCst) {
            return;
        }
        let (url, expected_sha) = {
            let mut g = self.inner.lock().unwrap();
            g.state = UpdateCheckState::Downloading;
            g.status_text = "Загрузка установщика...".to_string();
            g.error_text.clear();
            (g.download_url.clone(), g.expected_sha256.clone())
        };
        self.progress_atomic.store(0, Ordering::Relaxed);
        on_change();

        let me = Arc::clone(self);
        std::thread::spawn(move || {
            let res = me.download_and_launch(&url, &expected_sha, &on_change);
            if let Err(err) = res {
                let mut g = me.inner.lock().unwrap();
                g.state = UpdateCheckState::Error;
                g.error_text = err;
                g.status_text = "Ошибка загрузки".to_string();
            }
            me.downloading.store(false, Ordering::SeqCst);
            on_change();
        });
    }

    fn download_and_launch(
        &self,
        url: &str,
        expected_sha: &str,
        on_change: &dyn Fn(),
    ) -> Result<(), String> {
        let stripped = url
            .strip_prefix("https://")
            .ok_or_else(|| "Поддерживается только HTTPS".to_string())?;
        let (host, path) = stripped
            .split_once('/')
            .ok_or_else(|| "Некорректный URL загрузки".to_string())?;
        let full_path = format!("/{}", path);

        let dir = std::env::temp_dir().join("DinamicIsland").join("Update");
        let _ = std::fs::create_dir_all(&dir);
        let dest = dir.join("DynamicIslandWin_Setup.exe");

        let bytes = winhttp_download_with_progress(host, &full_path, |pct| {
            self.progress_atomic.store(pct, Ordering::Relaxed);
            on_change();
        })?;

        if bytes.len() < 100_000 || &bytes[0..2] != b"MZ" {
            return Err("Скачанный файл повреждён (некорректный PE-заголовок).".to_string());
        }

        if expected_sha.len() == 64 {
            let mut hasher = Sha256::new();
            hasher.update(&bytes);
            let actual = format!("{:x}", hasher.finalize());
            if !actual.eq_ignore_ascii_case(expected_sha) {
                return Err(
                    "Контрольная сумма SHA-256 не совпала — обновление отменено ради безопасности."
                        .to_string(),
                );
            }
        }

        {
            let mut f = File::create(&dest).map_err(|e| format!("Ошибка записи файла: {}", e))?;
            f.write_all(&bytes)
                .map_err(|e| format!("Ошибка записи файла: {}", e))?;
        }

        {
            let mut g = self.inner.lock().unwrap();
            g.state = UpdateCheckState::Installing;
            g.status_text = "Запуск установщика...".to_string();
        }
        on_change();

        Command::new(&dest)
            .arg("--silent")
            .spawn()
            .map_err(|e| format!("Не удалось запустить установщик: {}", e))?;
        std::process::exit(0);
    }
}

fn winhttp_get_bytes(host: &str, path: &str) -> Result<Vec<u8>, String> {
    winhttp_download_with_progress(host, path, |_| {})
}

fn winhttp_download_with_progress(
    host: &str,
    path: &str,
    on_pct: impl Fn(i32),
) -> Result<Vec<u8>, String> {
    unsafe {
        let ua = to_wide("DynamicIslandWin/4.0.0");
        let session = WinHttpOpen(
            PCWSTR(ua.as_ptr()),
            WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY,
            PCWSTR::null(),
            PCWSTR::null(),
            0,
        );
        if session.is_null() {
            return Err("WinHttpOpen failed".to_string());
        }
        let host_w = to_wide(host);
        let conn = WinHttpConnect(session, PCWSTR(host_w.as_ptr()), 443, 0);
        if conn.is_null() {
            let _ = WinHttpCloseHandle(session);
            return Err("WinHttpConnect failed".to_string());
        }
        let verb = to_wide("GET");
        let path_w = to_wide(path);
        let req = WinHttpOpenRequest(
            conn,
            PCWSTR(verb.as_ptr()),
            PCWSTR(path_w.as_ptr()),
            PCWSTR::null(),
            PCWSTR::null(),
            std::ptr::null(),
            WINHTTP_FLAG_SECURE,
        );
        if req.is_null() {
            let _ = WinHttpCloseHandle(conn);
            let _ = WinHttpCloseHandle(session);
            return Err("WinHttpOpenRequest failed".to_string());
        }

        let headers = to_wide("Accept: application/vnd.github+json\r\nCache-Control: no-cache\r\n");
        let ok = WinHttpSendRequest(req, Some(&headers[..headers.len() - 1]), None, 0, 0, 0).is_ok()
            && WinHttpReceiveResponse(req, std::ptr::null_mut()).is_ok();
        if !ok {
            let _ = WinHttpCloseHandle(req);
            let _ = WinHttpCloseHandle(conn);
            let _ = WinHttpCloseHandle(session);
            return Err("HTTP request failed".to_string());
        }

        let mut status: u32 = 0;
        let mut status_sz = std::mem::size_of::<u32>() as u32;
        let _ = WinHttpQueryHeaders(
            req,
            WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER,
            PCWSTR::null(),
            Some(&mut status as *mut u32 as *mut std::ffi::c_void),
            &mut status_sz,
            std::ptr::null_mut(),
        );
        if status >= 400 {
            let _ = WinHttpCloseHandle(req);
            let _ = WinHttpCloseHandle(conn);
            let _ = WinHttpCloseHandle(session);
            return Err(format!("HTTP {}", status));
        }

        let mut total_len: u32 = 0;
        let mut len_sz = std::mem::size_of::<u32>() as u32;
        let _ = WinHttpQueryHeaders(
            req,
            WINHTTP_QUERY_CONTENT_LENGTH | WINHTTP_QUERY_FLAG_NUMBER,
            PCWSTR::null(),
            Some(&mut total_len as *mut u32 as *mut std::ffi::c_void),
            &mut len_sz,
            std::ptr::null_mut(),
        );

        let mut out = Vec::new();
        let mut last_pct = -1;
        loop {
            let mut avail: u32 = 0;
            if WinHttpQueryDataAvailable(req, &mut avail).is_err() || avail == 0 {
                break;
            }
            let mut chunk = vec![0u8; avail as usize];
            let mut read: u32 = 0;
            if WinHttpReadData(req, chunk.as_mut_ptr() as *mut _, avail, &mut read).is_err()
                || read == 0
            {
                break;
            }
            out.extend_from_slice(&chunk[..read as usize]);
            if total_len > 0 {
                let pct = ((out.len() as u64 * 100) / total_len as u64).min(100) as i32;
                if pct != last_pct {
                    last_pct = pct;
                    on_pct(pct);
                }
            }
        }

        let _ = WinHttpCloseHandle(req);
        let _ = WinHttpCloseHandle(conn);
        let _ = WinHttpCloseHandle(session);
        Ok(out)
    }
}
