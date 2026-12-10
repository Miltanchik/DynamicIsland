use crate::gfx::{decode_image_file_wic, DecodedImage};
use std::sync::Arc;

pub struct CustomBackgroundEngine {
    loaded_path: String,
    image: Option<Arc<DecodedImage>>,
}

impl Default for CustomBackgroundEngine {
    fn default() -> Self {
        Self {
            loaded_path: String::new(),
            image: None,
        }
    }
}

impl CustomBackgroundEngine {
    pub fn ensure_loaded(&mut self, path: &str) {
        let trimmed = path.trim();
        if trimmed == self.loaded_path {
            return;
        }
        self.loaded_path = trimmed.to_string();
        if trimmed.is_empty() {
            self.image = None;
            return;
        }
        self.image = decode_image_file_wic(trimmed, 900).map(Arc::new);
    }

    pub fn current_image(&self) -> Option<Arc<DecodedImage>> {
        self.image.clone()
    }

    pub fn has_image(&self) -> bool {
        self.image.is_some()
    }
}
