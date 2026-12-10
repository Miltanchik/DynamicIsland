use crate::gfx::{decode_image_bytes_wic, DecodedImage};
use crate::players::{does_smtc_session_match_player, DiscoveredMusicPlayer};
use crate::theme::{extract_dominant_pair_bgra, Rgba};
use crate::win32::{send_media_next, send_media_play_pause, send_media_prev};
use std::collections::{HashMap, HashSet, VecDeque};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{Arc, Condvar, Mutex};
use std::time::{Duration, Instant};
use windows::Media::Control::{
    GlobalSystemMediaTransportControlsSession, GlobalSystemMediaTransportControlsSessionManager,
    GlobalSystemMediaTransportControlsSessionPlaybackStatus,
};
use windows::Media::MediaPlaybackType;
use windows::Storage::Streams::DataReader;
use windows::Win32::System::Com::{CoInitializeEx, CoUninitialize, COINIT_MULTITHREADED};

const PURE_MUSIC_ONLY_KEYWORDS: &[&str] = &[
    "яндекс",
    "yandexmusic",
    "yandex.music",
    "ru.yandex.desktop.music",
    "spotify",
    "aimp",
    "foobar",
    "itunes",
    "applemusic",
    "zunemusic",
    "music.ui",
    "deezer",
    "tidal",
    "soundcloud",
    "vkmusic",
    "vk music",
    "winamp",
    "musicbee",
];

const DEDICATED_VIDEO_APP_KEYWORDS: &[&str] = &[
    "vlc",
    "mpv",
    "mpc-hc",
    "mpc-be",
    "potplayer",
    "kmplayer",
    "gom",
    "zunevideo",
    "video.ui",
    "smplayer",
];

pub fn is_browser_app_id(app_id_or_name: &str) -> bool {
    let low = app_id_or_name.to_lowercase();
    if low.is_empty() {
        return false;
    }
    if low.contains("yandexmusic")
        || low.contains("yandex.music")
        || low.contains("music.yandex")
        || low.contains("яндекс музык")
        || low.contains("ru.yandex.desktop.music")
    {
        return false;
    }
    if low.contains("chrome")
        || low.contains("msedge")
        || low.contains("firefox")
        || low.contains("308046b0af4a39cb")
        || low.contains("opera")
        || low.contains("brave")
        || low.contains("vivaldi")
        || low.contains("browser")
        || low.contains("waterfox")
        || low.contains("thorium")
        || low.contains("librewolf")
        || low.contains("floorp")
        || low.contains("whale")
    {
        return true;
    }
    let stem = low.trim_end_matches(".exe");
    matches!(stem, "yandex" | "arc" | "zen")
}

pub fn is_pure_music_only_app(app_id: &str) -> bool {
    let low = app_id.to_lowercase();
    PURE_MUSIC_ONLY_KEYWORDS.iter().any(|k| low.contains(k))
}

pub fn is_dedicated_video_app(app_id: &str) -> bool {
    let low = app_id.to_lowercase();
    DEDICATED_VIDEO_APP_KEYWORDS.iter().any(|k| low.contains(k))
}

pub fn format_friendly_app_name(app_id: &str) -> String {
    let low = app_id.to_lowercase();
    if low.contains("yandexmusic")
        || low.contains("yandex.music")
        || low.contains("ru.yandex.desktop.music")
        || low.contains("яндекс музык")
    {
        return "Яндекс Музыка".to_string();
    }
    if low.contains("spotify") {
        return "Spotify".to_string();
    }
    if low.contains("vkmusic") || low.contains("vk music") {
        return "VK Музыка".to_string();
    }
    if low.contains("youtube music") || low.contains("youtube-music") {
        return "YouTube Music".to_string();
    }
    if low.contains("applemusic") || low.contains("itunes") {
        return "Apple Music".to_string();
    }
    if low.contains("aimp") {
        return "AIMP".to_string();
    }
    if low.contains("foobar") {
        return "foobar2000".to_string();
    }
    if low.contains("vlc") {
        return "VLC".to_string();
    }
    if low.contains("opera") {
        return "Opera".to_string();
    }
    if low.contains("chrome") {
        return "Chrome".to_string();
    }
    if low.contains("msedge") {
        return "Edge".to_string();
    }
    if low.contains("firefox") || low.contains("308046b0af4a39cb") {
        return "Firefox".to_string();
    }
    if low.contains("brave") {
        return "Brave".to_string();
    }
    if low.contains("telegram") {
        return "Telegram".to_string();
    }
    let clean = app_id
        .rsplit(|c| c == '\\' || c == '/' || c == '!')
        .next()
        .unwrap_or(app_id)
        .trim_end_matches(".exe")
        .trim_end_matches(".EXE");
    if clean.is_empty() {
        "Плеер".to_string()
    } else {
        clean.to_string()
    }
}

#[derive(Clone)]
pub struct MediaSessionSnapshot {
    pub app_id: String,
    pub display_app_name: String,
    pub title: String,
    pub artist: String,
    pub is_playing: bool,
    pub is_dedicated_player: bool,
    pub is_video: bool,
    pub position_sec: f64,
    pub duration_sec: f64,
    pub has_live_session: bool,
    pub cover: Option<Arc<DecodedImage>>,
    pub cover_color1: Rgba,
    pub cover_color2: Rgba,
    pub has_cover_colors: bool,
}

impl Default for MediaSessionSnapshot {
    fn default() -> Self {
        Self {
            app_id: String::new(),
            display_app_name: String::new(),
            title: "Не воспроизводится".to_string(),
            artist: "Запустите плеер".to_string(),
            is_playing: false,
            is_dedicated_player: false,
            is_video: false,
            position_sec: 0.0,
            duration_sec: 0.0,
            has_live_session: false,
            cover: None,
            cover_color1: Rgba::rgb(34, 211, 238),
            cover_color2: Rgba::rgb(168, 85, 247),
            has_cover_colors: false,
        }
    }
}

impl MediaSessionSnapshot {
    pub fn track_key(&self) -> String {
        if !self.has_live_session || self.title.trim().is_empty() {
            return String::new();
        }
        format!(
            "{} — {}",
            self.artist.trim().to_lowercase(),
            self.title.trim().to_lowercase()
        )
    }
}

#[derive(Debug, Clone)]
pub enum TransportCmd {
    PlayPause { app_id: String },
    Play { app_id: String },
    Pause { app_id: String },
    Next { app_id: String },
    Prev { app_id: String },
    Seek { app_id: String, ratio: f64 },
}

struct CachedCover {
    img: Arc<DecodedImage>,
    c1: Rgba,
    c2: Rgba,
}

struct SelectionState {
    manual_selected_app_id: String,
    pending_launch_player: Option<(DiscoveredMusicPlayer, Instant)>,
    prev_playing_app_ids: HashSet<String>,
    selected_index: usize,
}

pub struct MultiPlayerMediaController {
    sel: Mutex<SelectionState>,
    covers: Mutex<HashMap<String, CachedCover>>,
    cover_order: Mutex<VecDeque<String>>,
    cmd_queue: Mutex<VecDeque<TransportCmd>>,
    cmd_cvar: Condvar,
    stop_flag: AtomicBool,
    pub smtc_video_playing_now: AtomicBool,
    pub smtc_browser_playing_now: AtomicBool,
    cover_gen: AtomicU64,
}

impl MultiPlayerMediaController {
    pub fn start() -> Arc<Self> {
        let ctrl = Arc::new(Self {
            sel: Mutex::new(SelectionState {
                manual_selected_app_id: String::new(),
                pending_launch_player: None,
                prev_playing_app_ids: HashSet::new(),
                selected_index: 0,
            }),
            covers: Mutex::new(HashMap::new()),
            cover_order: Mutex::new(VecDeque::new()),
            cmd_queue: Mutex::new(VecDeque::new()),
            cmd_cvar: Condvar::new(),
            stop_flag: AtomicBool::new(false),
            smtc_video_playing_now: AtomicBool::new(false),
            smtc_browser_playing_now: AtomicBool::new(false),
            cover_gen: AtomicU64::new(0),
        });

        let c_clone = Arc::clone(&ctrl);
        std::thread::Builder::new()
            .name("DynamicIslandTransportWorker".to_string())
            .spawn(move || c_clone.transport_worker_loop())
            .ok();

        ctrl
    }

    pub fn stop(&self) {
        self.stop_flag.store(true, Ordering::SeqCst);
        self.cmd_cvar.notify_all();
    }

    pub fn select_player_by_app_id(&self, app_id: &str) {
        if let Ok(mut st) = self.sel.lock() {
            st.manual_selected_app_id = app_id.to_string();
            st.pending_launch_player = None;
        }
    }

    pub fn expect_launched_player(&self, player: DiscoveredMusicPlayer, ttl_ms: u64) {
        if let Ok(mut st) = self.sel.lock() {
            st.pending_launch_player = Some((
                player,
                Instant::now() + Duration::from_millis(ttl_ms.max(3000)),
            ));
        }
    }

    pub fn cycle_next_player(&self, players: &[MediaSessionSnapshot], cur_app_id: &str) -> String {
        if players.len() <= 1 {
            return String::new();
        }
        let mut st = self.sel.lock().unwrap();
        let cur_idx = players
            .iter()
            .position(|p| p.app_id.eq_ignore_ascii_case(cur_app_id))
            .unwrap_or_else(|| st.selected_index.min(players.len() - 1));
        let next_idx = (cur_idx + 1) % players.len();
        st.selected_index = next_idx;
        st.manual_selected_app_id = players[next_idx].app_id.clone();
        st.pending_launch_player = None;
        st.manual_selected_app_id.clone()
    }

    pub fn enqueue_transport(&self, cmd: TransportCmd) {
        if let Ok(mut q) = self.cmd_queue.lock() {
            // Coalesce redundant seek commands for smooth scrubbing
            if matches!(cmd, TransportCmd::Seek { .. }) {
                q.retain(|c| !matches!(c, TransportCmd::Seek { .. }));
            }
            if q.len() >= 8 {
                q.pop_front();
            }
            q.push_back(cmd);
        }
        self.cmd_cvar.notify_one();
    }

    /// Query all active SMTC sessions on Windows, applying pinning, pending launch matching & cover cache
    pub fn query_all_players(
        &self,
        prefer_dedicated_players: bool,
    ) -> (Vec<MediaSessionSnapshot>, MediaSessionSnapshot, usize) {
        let mgr = match GlobalSystemMediaTransportControlsSessionManager::RequestAsync()
            .and_then(|op| op.get())
        {
            Ok(m) => m,
            Err(_) => {
                self.smtc_video_playing_now.store(false, Ordering::Relaxed);
                self.smtc_browser_playing_now.store(false, Ordering::Relaxed);
                return (Vec::new(), MediaSessionSnapshot::default(), 0);
            }
        };

        let sessions = match mgr.GetSessions() {
            Ok(s) => s,
            Err(_) => {
                self.smtc_video_playing_now.store(false, Ordering::Relaxed);
                self.smtc_browser_playing_now.store(false, Ordering::Relaxed);
                return (Vec::new(), MediaSessionSnapshot::default(), 0);
            }
        };

        let mut list = Vec::new();
        let mut any_video = false;
        let mut any_browser_media = false;

        let count = sessions.Size().unwrap_or(0);
        for i in 0..count {
            let ses = match sessions.GetAt(i) {
                Ok(s) => s,
                Err(_) => continue,
            };
            let app_id = ses
                .SourceAppUserModelId()
                .map(|h| h.to_string_lossy())
                .unwrap_or_default();
            if app_id.is_empty() {
                continue;
            }

            let pb = ses.GetPlaybackInfo().ok();
            let is_playing = pb
                .as_ref()
                .and_then(|p| p.PlaybackStatus().ok())
                .map(|st| st == GlobalSystemMediaTransportControlsSessionPlaybackStatus::Playing)
                .unwrap_or(false);
            let pb_type = pb
                .as_ref()
                .and_then(|p| p.PlaybackType().ok())
                .and_then(|r| r.Value().ok());

            let props = ses.TryGetMediaPropertiesAsync().ok().and_then(|op| op.get().ok());
            let title = props
                .as_ref()
                .and_then(|p| p.Title().ok())
                .map(|h| h.to_string_lossy())
                .unwrap_or_default();
            let artist = props
                .as_ref()
                .and_then(|p| p.Artist().ok())
                .map(|h| h.to_string_lossy())
                .unwrap_or_default();

            let tl = ses.GetTimelineProperties().ok();
            let mut dur_sec = 0.0f64;
            let mut pos_sec = 0.0f64;
            if let Some(t) = tl {
                let start = t.StartTime().map(|d| d.Duration).unwrap_or(0);
                let end = t.EndTime().map(|d| d.Duration).unwrap_or(0);
                let pos = t.Position().map(|d| d.Duration).unwrap_or(0);
                let span = (end - start).max(0);
                dur_sec = span as f64 / 10_000_000.0;
                pos_sec = (pos - start).max(0) as f64 / 10_000_000.0;
                if dur_sec > 0.0 {
                    pos_sec = pos_sec.clamp(0.0, dur_sec);
                }
            }

            let title_low = title.to_lowercase();
            let is_video_ext = [".mp4", ".mkv", ".avi", ".webm", ".mov", ".wmv", ".m4v"]
                .iter()
                .any(|ext| title_low.ends_with(ext));
            let is_pure_music = is_pure_music_only_app(&app_id);
            let is_video = !is_pure_music
                && (pb_type == Some(MediaPlaybackType::Video)
                    || is_dedicated_video_app(&app_id)
                    || is_video_ext);

            if is_playing && is_video {
                any_video = true;
            }
            if is_playing && is_browser_app_id(&app_id) && pb_type != Some(MediaPlaybackType::Music)
            {
                any_browser_media = true;
            }

            let cache_key = format!("{}::{}::{}", app_id.to_lowercase(), artist, title);
            let mut snap = MediaSessionSnapshot {
                display_app_name: format_friendly_app_name(&app_id),
                is_dedicated_player: is_pure_music,
                app_id,
                title: if title.trim().is_empty() {
                    "Без названия".to_string()
                } else {
                    title
                },
                artist,
                is_playing,
                is_video,
                position_sec: pos_sec,
                duration_sec: dur_sec,
                has_live_session: true,
                cover: None,
                cover_color1: Rgba::rgb(34, 211, 238),
                cover_color2: Rgba::rgb(168, 85, 247),
                has_cover_colors: false,
            };

            // Attach cached cover or decode synchronously from WinRT thumbnail stream (fast in-memory WIC)
            if let Some(cached) = self.get_cached_cover(&cache_key) {
                snap.cover = Some(cached.img);
                snap.cover_color1 = cached.c1;
                snap.cover_color2 = cached.c2;
                snap.has_cover_colors = true;
            } else if let Some(ref p) = props {
                if let Ok(thumb_ref) = p.Thumbnail() {
                    if let Some((img, c1, c2)) = Self::decode_thumbnail_ref(&thumb_ref) {
                        let arc_img = Arc::new(img);
                        self.store_cached_cover(cache_key, Arc::clone(&arc_img), c1, c2);
                        snap.cover = Some(arc_img);
                        snap.cover_color1 = c1;
                        snap.cover_color2 = c2;
                        snap.has_cover_colors = true;
                    }
                }
            }

            list.push(snap);
        }

        self.smtc_video_playing_now
            .store(any_video, Ordering::Relaxed);
        self.smtc_browser_playing_now
            .store(any_browser_media, Ordering::Relaxed);

        if list.is_empty() {
            return (list, MediaSessionSnapshot::default(), 0);
        }

        // Pinning & auto-switch logic (1:1 with C# v3.6.10)
        let pinned_app_id = {
            let mut st = self.sel.lock().unwrap();

            if let Some((ref expected, deadline)) = st.pending_launch_player {
                if Instant::now() > deadline {
                    st.pending_launch_player = None;
                } else if let Some(matched) = list
                    .iter()
                    .find(|s| does_smtc_session_match_player(s, expected))
                {
                    st.manual_selected_app_id = matched.app_id.clone();
                    st.pending_launch_player = None;
                }
            }

            if !st.manual_selected_app_id.is_empty() {
                let manual_still_exists = list
                    .iter()
                    .any(|it| it.app_id.eq_ignore_ascii_case(&st.manual_selected_app_id));
                let external_newly_started = list.iter().any(|it| {
                    !it.app_id.eq_ignore_ascii_case(&st.manual_selected_app_id)
                        && it.is_playing
                        && !st.prev_playing_app_ids.contains(&it.app_id)
                });
                if !manual_still_exists || external_newly_started {
                    st.manual_selected_app_id.clear();
                }
            }

            st.prev_playing_app_ids.clear();
            for it in &list {
                if it.is_playing {
                    st.prev_playing_app_ids.insert(it.app_id.clone());
                }
            }
            st.manual_selected_app_id.clone()
        };

        let mut best_idx = 0usize;
        let mut best_score = i32::MIN;
        for (i, item) in list.iter().enumerate() {
            let mut score = 0;
            if item.is_playing {
                score += 1000;
            }
            if prefer_dedicated_players && item.is_dedicated_player {
                score += 450;
            }
            if !pinned_app_id.is_empty() && item.app_id.eq_ignore_ascii_case(&pinned_app_id) {
                score += 5000;
            }
            if score > best_score {
                best_score = score;
                best_idx = i;
            }
        }

        if let Ok(mut st) = self.sel.lock() {
            st.selected_index = best_idx;
        }
        let active = list[best_idx].clone();
        (list, active, best_idx)
    }

    fn get_cached_cover(&self, key: &str) -> Option<CachedCover> {
        let g = self.covers.lock().ok()?;
        g.get(key).map(|c| CachedCover {
            img: Arc::clone(&c.img),
            c1: c.c1,
            c2: c.c2,
        })
    }

    fn store_cached_cover(&self, key: String, img: Arc<DecodedImage>, c1: Rgba, c2: Rgba) {
        let _ = self.cover_gen.fetch_add(1, Ordering::Relaxed);
        if let (Ok(mut map), Ok(mut order)) = (self.covers.lock(), self.cover_order.lock()) {
            if !map.contains_key(&key) {
                if order.len() >= 12 {
                    if let Some(old) = order.pop_front() {
                        map.remove(&old);
                    }
                }
                order.push_back(key.clone());
            }
            map.insert(key, CachedCover { img, c1, c2 });
        }
    }

    fn decode_thumbnail_ref(
        thumb: &windows::Storage::Streams::IRandomAccessStreamReference,
    ) -> Option<(DecodedImage, Rgba, Rgba)> {
        let stream = thumb.OpenReadAsync().ok()?.get().ok()?;
        let size = stream.Size().ok()? as u32;
        if size == 0 || size > 12 * 1024 * 1024 {
            return None;
        }
        let reader = DataReader::CreateDataReader(&stream).ok()?;
        let loaded = reader.LoadAsync(size).ok()?.get().ok()?;
        if loaded == 0 {
            return None;
        }
        let mut bytes = vec![0u8; loaded as usize];
        reader.ReadBytes(&mut bytes).ok()?;
        let img = decode_image_bytes_wic(&bytes, 92)?;
        let (c1, c2) = extract_dominant_pair_bgra(&img.bgra, img.width, img.height);
        Some((img, c1, c2))
    }

    fn find_native_session(
        &self,
        app_id: &str,
    ) -> Option<GlobalSystemMediaTransportControlsSession> {
        let mgr = GlobalSystemMediaTransportControlsSessionManager::RequestAsync()
            .ok()?
            .get()
            .ok()?;
        let sessions = mgr.GetSessions().ok()?;
        let count = sessions.Size().unwrap_or(0);
        for i in 0..count {
            if let Ok(s) = sessions.GetAt(i) {
                let id = s
                    .SourceAppUserModelId()
                    .map(|h| h.to_string_lossy())
                    .unwrap_or_default();
                if id.eq_ignore_ascii_case(app_id) {
                    return Some(s);
                }
            }
        }
        None
    }

    fn transport_worker_loop(&self) {
        unsafe {
            let _ = CoInitializeEx(None, COINIT_MULTITHREADED);
        }
        while !self.stop_flag.load(Ordering::Relaxed) {
            let cmd = {
                let mut q = self.cmd_queue.lock().unwrap();
                while q.is_empty() && !self.stop_flag.load(Ordering::Relaxed) {
                    q = self.cmd_cvar.wait(q).unwrap();
                }
                q.pop_front()
            };
            let Some(cmd) = cmd else { continue };
            self.execute_cmd_sync(cmd);
        }
        unsafe {
            CoUninitialize();
        }
    }

    fn execute_cmd_sync(&self, cmd: TransportCmd) {
        match cmd {
            TransportCmd::PlayPause { app_id } => {
                if let Some(s) = self.find_native_session(&app_id) {
                    let is_playing = s
                        .GetPlaybackInfo()
                        .ok()
                        .and_then(|p| p.PlaybackStatus().ok())
                        .map(|st| {
                            st == GlobalSystemMediaTransportControlsSessionPlaybackStatus::Playing
                        })
                        .unwrap_or(false);
                    let ok = if is_playing {
                        s.TryPauseAsync()
                            .ok()
                            .and_then(|op| op.get().ok())
                            .unwrap_or(false)
                    } else {
                        s.TryPlayAsync()
                            .ok()
                            .and_then(|op| op.get().ok())
                            .unwrap_or(false)
                    };
                    if !ok {
                        let _ = s.TryTogglePlayPauseAsync().ok().and_then(|op| op.get().ok());
                    }
                } else {
                    send_media_play_pause();
                }
            }
            TransportCmd::Play { app_id } => {
                if let Some(s) = self.find_native_session(&app_id) {
                    let _ = s.TryPlayAsync().ok().and_then(|op| op.get().ok());
                }
            }
            TransportCmd::Pause { app_id } => {
                if let Some(s) = self.find_native_session(&app_id) {
                    let _ = s.TryPauseAsync().ok().and_then(|op| op.get().ok());
                }
            }
            TransportCmd::Next { app_id } => {
                if let Some(s) = self.find_native_session(&app_id) {
                    let _ = s.TrySkipNextAsync().ok().and_then(|op| op.get().ok());
                } else {
                    send_media_next();
                }
            }
            TransportCmd::Prev { app_id } => {
                if let Some(s) = self.find_native_session(&app_id) {
                    let _ = s.TrySkipPreviousAsync().ok().and_then(|op| op.get().ok());
                } else {
                    send_media_prev();
                }
            }
            TransportCmd::Seek { app_id, ratio } => {
                if let Some(s) = self.find_native_session(&app_id) {
                    if let Ok(tl) = s.GetTimelineProperties() {
                        let start = tl.StartTime().map(|d| d.Duration).unwrap_or(0);
                        let end = tl.EndTime().map(|d| d.Duration).unwrap_or(0);
                        let span = (end - start).max(0);
                        if span > 0 {
                            let target = start + ((span as f64) * ratio.clamp(0.0, 1.0)) as i64;
                            let _ = s
                                .TryChangePlaybackPositionAsync(target)
                                .ok()
                                .and_then(|op| op.get().ok());
                        }
                    }
                }
            }
        }
    }
}
