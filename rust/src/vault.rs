use crate::gfx::{decode_image_file_wic, DecodedImage};
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use std::time::{SystemTime, UNIX_EPOCH};

#[derive(Clone)]
pub struct VaultCaptureItem {
    pub id: u64,
    pub file_path: PathBuf,
    pub timestamp_label: String,
    pub thumb: Option<Arc<DecodedImage>>,
    pub selected: bool,
}

pub struct ScreenshotVaultManager {
    pub vault_dir: PathBuf,
    items: Mutex<Vec<VaultCaptureItem>>,
    next_id: Mutex<u64>,
}

impl ScreenshotVaultManager {
    pub fn new() -> Arc<Self> {
        let dir = std::env::temp_dir()
            .join("DinamicIsland")
            .join("SessionCaptures");
        let _ = std::fs::create_dir_all(&dir);
        Arc::new(Self {
            vault_dir: dir,
            items: Mutex::new(Vec::new()),
            next_id: Mutex::new(1),
        })
    }

    pub fn count(&self) -> usize {
        self.items.lock().map(|g| g.len()).unwrap_or(0)
    }

    pub fn selected_count(&self) -> usize {
        self.items
            .lock()
            .map(|g| g.iter().filter(|i| i.selected).count())
            .unwrap_or(0)
    }

    pub fn snapshot(&self) -> Vec<VaultCaptureItem> {
        self.items.lock().map(|g| g.clone()).unwrap_or_default()
    }

    pub fn toggle_select(&self, id: u64) {
        if let Ok(mut g) = self.items.lock() {
            if let Some(it) = g.iter_mut().find(|x| x.id == id) {
                it.selected = !it.selected;
            }
        }
    }

    pub fn delete_selected(&self) {
        if let Ok(mut g) = self.items.lock() {
            g.retain(|it| {
                if it.selected {
                    let _ = std::fs::remove_file(&it.file_path);
                    false
                } else {
                    true
                }
            });
        }
    }

    pub fn clear_all(&self) {
        if let Ok(mut g) = self.items.lock() {
            for it in g.drain(..) {
                let _ = std::fs::remove_file(&it.file_path);
            }
        }
    }

    pub fn add_file_capture(&self, src_path: PathBuf, label: String) {
        let thumb = decode_image_file_wic(&src_path.to_string_lossy(), 256).map(Arc::new);
        let id = {
            let mut nid = self.next_id.lock().unwrap();
            let v = *nid;
            *nid += 1;
            v
        };
        if let Ok(mut g) = self.items.lock() {
            g.insert(
                0,
                VaultCaptureItem {
                    id,
                    file_path: src_path,
                    timestamp_label: label,
                    thumb,
                    selected: false,
                },
            );
            if g.len() > 24 {
                g.truncate(24);
            }
        }
    }

    pub fn scan_screenshots_folder(&self) {
        let Some(profile) = std::env::var_os("USERPROFILE") else {
            return;
        };
        let dir = PathBuf::from(profile).join("Pictures").join("Screenshots");
        let Ok(entries) = std::fs::read_dir(&dir) else {
            return;
        };
        let existing: std::collections::HashSet<PathBuf> = self
            .items
            .lock()
            .map(|g| g.iter().map(|i| i.file_path.clone()).collect())
            .unwrap_or_default();

        let now = SystemTime::now();
        for e in entries.flatten() {
            let p = e.path();
            if p.extension()
                .and_then(|s| s.to_str())
                .map(|s| s.eq_ignore_ascii_case("png"))
                != Some(true)
            {
                continue;
            }
            if existing.contains(&p) {
                continue;
            }
            if let Ok(meta) = e.metadata() {
                if let Ok(modified) = meta.modified() {
                    if let Ok(age) = now.duration_since(modified) {
                        if age.as_secs() <= 15 {
                            let secs = modified
                                .duration_since(UNIX_EPOCH)
                                .unwrap_or_default()
                                .as_secs();
                            let hh = (secs / 3600) % 24;
                            let mm = (secs / 60) % 60;
                            self.add_file_capture(p, format!("{:02}:{:02}", hh, mm));
                        }
                    }
                }
            }
        }
    }
}
