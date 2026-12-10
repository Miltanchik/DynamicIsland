use std::ffi::c_void;
use std::sync::atomic::{AtomicBool, AtomicI32, Ordering};
use std::sync::Arc;
use std::time::{Duration, Instant};
use windows::core::{PCSTR, PCWSTR};
use windows::Win32::NetworkManagement::IpHelper::{FreeMibTable, GetIfTable2, MIB_IF_TABLE2};
use windows::Win32::System::LibraryLoader::{GetProcAddress, LoadLibraryW};
use windows::Win32::System::Performance::{
    PdhAddEnglishCounterW, PdhCloseQuery, PdhCollectQueryData, PdhGetFormattedCounterArrayW,
    PdhGetFormattedCounterValue, PdhOpenQueryW, PDH_FMT_COUNTERVALUE, PDH_FMT_COUNTERVALUE_ITEM_W,
    PDH_FMT_DOUBLE,
};
use windows::Win32::System::SystemInformation::{GlobalMemoryStatusEx, MEMORYSTATUSEX};

use crate::win32::to_wide;

// NVML FFI types
type NvmlInitV2Fn = unsafe extern "C" fn() -> i32;
type NvmlDeviceGetHandleFn = unsafe extern "C" fn(u32, *mut *mut c_void) -> i32;
type NvmlDeviceGetUtilFn = unsafe extern "C" fn(*mut c_void, *mut NvmlUtilization) -> i32;
type NvmlDeviceGetTempFn = unsafe extern "C" fn(*mut c_void, u32, *mut u32) -> i32;

#[repr(C)]
struct NvmlUtilization {
    gpu: u32,
    memory: u32,
}

pub struct MicroTelemetryService {
    pub cpu_load_pct: AtomicI32,
    pub ram_load_pct: AtomicI32,
    pub gpu_load_pct: AtomicI32,
    pub has_real_gpu_load: AtomicBool,
    pub gpu_temp_c: AtomicI32,
    pub has_real_gpu_temp: AtomicBool,
    pub ping_ms: AtomicI32,
    pub down_kbps: AtomicI32,
    pub up_kbps: AtomicI32,
    stop_flag: AtomicBool,
}

impl MicroTelemetryService {
    pub fn start() -> Arc<Self> {
        let svc = Arc::new(Self {
            cpu_load_pct: AtomicI32::new(0),
            ram_load_pct: AtomicI32::new(0),
            gpu_load_pct: AtomicI32::new(0),
            has_real_gpu_load: AtomicBool::new(false),
            gpu_temp_c: AtomicI32::new(0),
            has_real_gpu_temp: AtomicBool::new(false),
            ping_ms: AtomicI32::new(-1),
            down_kbps: AtomicI32::new(0),
            up_kbps: AtomicI32::new(0),
            stop_flag: AtomicBool::new(false),
        });

        let s_clone = Arc::clone(&svc);
        std::thread::Builder::new()
            .name("DynamicIslandTelemetry".to_string())
            .spawn(move || s_clone.worker_loop())
            .ok();

        svc
    }

    pub fn stop(&self) {
        self.stop_flag.store(true, Ordering::SeqCst);
    }

    pub fn format_neon_telemetry_line(&self) -> String {
        let cpu = self.cpu_load_pct.load(Ordering::Relaxed);
        let ram = self.ram_load_pct.load(Ordering::Relaxed);
        let has_gpu = self.has_real_gpu_load.load(Ordering::Relaxed);
        let gpu = self.gpu_load_pct.load(Ordering::Relaxed);
        let has_temp = self.has_real_gpu_temp.load(Ordering::Relaxed);
        let temp = self.gpu_temp_c.load(Ordering::Relaxed);
        let ping = self.ping_ms.load(Ordering::Relaxed);

        let mut parts = Vec::with_capacity(4);
        parts.push(format!("CPU {}%", cpu));
        if has_gpu {
            if has_temp && temp > 0 {
                parts.push(format!("GPU {}% {}°C", gpu, temp));
            } else {
                parts.push(format!("GPU {}%", gpu));
            }
        }
        parts.push(format!("RAM {}%", ram));
        if ping >= 0 {
            parts.push(format!("{}ms", ping));
        }
        parts.join("  ·  ")
    }

    pub fn format_compact_metrics(&self) -> String {
        let cpu = self.cpu_load_pct.load(Ordering::Relaxed);
        let ram = self.ram_load_pct.load(Ordering::Relaxed);
        let down = self.down_kbps.load(Ordering::Relaxed) as f32 / 1024.0;
        if down >= 0.1 {
            format!("CPU {}% · RAM {}% · ↓{:.1}M", cpu, ram, down)
        } else {
            format!("CPU {}% · RAM {}%", cpu, ram)
        }
    }

    fn sample_network_bytes() -> (u64, u64) {
        unsafe {
            let mut table_ptr: *mut MIB_IF_TABLE2 = std::ptr::null_mut();
            if GetIfTable2(&mut table_ptr).is_err() || table_ptr.is_null() {
                return (0, 0);
            }
            let num = (*table_ptr).NumEntries as usize;
            let rows = std::slice::from_raw_parts((*table_ptr).Table.as_ptr(), num);
            let mut rx = 0u64;
            let mut tx = 0u64;
            for r in rows {
                // Skip loopback (type 24)
                if r.Type != 24 && r.InOctets > 0 {
                    rx = rx.saturating_add(r.InOctets);
                    tx = tx.saturating_add(r.OutOctets);
                }
            }
            FreeMibTable(table_ptr as *const c_void);
            (rx, tx)
        }
    }

    fn worker_loop(&self) {
        // Initialize PDH for CPU (% Processor Utility, fallback % Processor Time) + GPU Engine 3D
        let mut pdh_query: isize = 0;
        let mut cpu_counter: isize = 0;
        let mut gpu_counter: isize = 0;
        let mut has_pdh_cpu = false;
        let mut has_pdh_gpu = false;

        unsafe {
            if PdhOpenQueryW(PCWSTR::null(), 0, &mut pdh_query) == 0 {
                let util_path = to_wide(r"\Processor Information(_Total)\% Processor Utility");
                let time_path = to_wide(r"\Processor(_Total)\% Processor Time");
                if PdhAddEnglishCounterW(pdh_query, PCWSTR(util_path.as_ptr()), 0, &mut cpu_counter) == 0
                    || PdhAddEnglishCounterW(pdh_query, PCWSTR(time_path.as_ptr()), 0, &mut cpu_counter) == 0
                {
                    has_pdh_cpu = true;
                }
                let gpu_path = to_wide(r"\GPU Engine(*engtype_3D*)\Utilization Percentage");
                if PdhAddEnglishCounterW(pdh_query, PCWSTR(gpu_path.as_ptr()), 0, &mut gpu_counter) == 0 {
                    has_pdh_gpu = true;
                }
                let _ = PdhCollectQueryData(pdh_query);
            }
        }

        // Try dynamic NVML (NVIDIA GPU utilization & temp)
        let mut nvml_dev: *mut c_void = std::ptr::null_mut();
        let mut nvml_util_fn: Option<NvmlDeviceGetUtilFn> = None;
        let mut nvml_temp_fn: Option<NvmlDeviceGetTempFn> = None;
        unsafe {
            let dll_w = to_wide("nvml.dll");
            if let Ok(hmod) = LoadLibraryW(PCWSTR(dll_w.as_ptr())) {
                if let (Some(init_p), Some(handle_p), Some(util_p), Some(temp_p)) = (
                    GetProcAddress(hmod, PCSTR(b"nvmlInit_v2\0".as_ptr())),
                    GetProcAddress(hmod, PCSTR(b"nvmlDeviceGetHandleByIndex_v2\0".as_ptr())),
                    GetProcAddress(hmod, PCSTR(b"nvmlDeviceGetUtilizationRates\0".as_ptr())),
                    GetProcAddress(hmod, PCSTR(b"nvmlDeviceGetTemperature\0".as_ptr())),
                ) {
                    let init_f: NvmlInitV2Fn = std::mem::transmute(init_p);
                    let handle_f: NvmlDeviceGetHandleFn = std::mem::transmute(handle_p);
                    if init_f() == 0 && handle_f(0, &mut nvml_dev) == 0 && !nvml_dev.is_null() {
                        nvml_util_fn = Some(std::mem::transmute(util_p));
                        nvml_temp_fn = Some(std::mem::transmute(temp_p));
                    }
                }
            }
        }

        let (mut prev_rx, mut prev_tx) = Self::sample_network_bytes();
        let mut prev_net_t = Instant::now();
        let mut last_ping_t = Instant::now() - Duration::from_secs(10);

        while !self.stop_flag.load(Ordering::Relaxed) {
            std::thread::sleep(Duration::from_millis(1000));
            if self.stop_flag.load(Ordering::Relaxed) {
                break;
            }

            // RAM
            unsafe {
                let mut ms = MEMORYSTATUSEX {
                    dwLength: std::mem::size_of::<MEMORYSTATUSEX>() as u32,
                    ..Default::default()
                };
                if GlobalMemoryStatusEx(&mut ms).is_ok() {
                    self.ram_load_pct
                        .store((ms.dwMemoryLoad as i32).clamp(0, 100), Ordering::Relaxed);
                }
            }

            // PDH CPU + GPU Engine 3D
            let mut got_gpu = false;
            if has_pdh_cpu || has_pdh_gpu {
                unsafe {
                    if PdhCollectQueryData(pdh_query) == 0 {
                        if has_pdh_cpu {
                            let mut val = PDH_FMT_COUNTERVALUE::default();
                            if PdhGetFormattedCounterValue(cpu_counter, PDH_FMT_DOUBLE, None, &mut val) == 0 {
                                let pct = (val.Anonymous.doubleValue.round() as i32).clamp(0, 100);
                                self.cpu_load_pct.store(pct, Ordering::Relaxed);
                            }
                        }
                        if has_pdh_gpu && nvml_util_fn.is_none() {
                            let mut buf_sz = 0u32;
                            let mut item_cnt = 0u32;
                            let _ = PdhGetFormattedCounterArrayW(
                                gpu_counter,
                                PDH_FMT_DOUBLE,
                                &mut buf_sz,
                                &mut item_cnt,
                                None,
                            );
                            if buf_sz > 0 && item_cnt > 0 {
                                let mut raw = vec![0u8; buf_sz as usize];
                                let ptr = raw.as_mut_ptr() as *mut PDH_FMT_COUNTERVALUE_ITEM_W;
                                if PdhGetFormattedCounterArrayW(
                                    gpu_counter,
                                    PDH_FMT_DOUBLE,
                                    &mut buf_sz,
                                    &mut item_cnt,
                                    Some(ptr),
                                ) == 0
                                {
                                    let items = std::slice::from_raw_parts(ptr, item_cnt as usize);
                                    let mut sum = 0.0f64;
                                    for it in items {
                                        if it.FmtValue.CStatus == 0 {
                                            sum += it.FmtValue.Anonymous.doubleValue.max(0.0);
                                        }
                                    }
                                    self.gpu_load_pct
                                        .store((sum.round() as i32).clamp(0, 100), Ordering::Relaxed);
                                    self.has_real_gpu_load.store(true, Ordering::Relaxed);
                                    got_gpu = true;
                                }
                            }
                        }
                    }
                }
            }

            // NVML GPU
            if !got_gpu {
                if let Some(util_f) = nvml_util_fn {
                    unsafe {
                        let mut u = NvmlUtilization { gpu: 0, memory: 0 };
                        if util_f(nvml_dev, &mut u) == 0 {
                            self.gpu_load_pct
                                .store((u.gpu as i32).clamp(0, 100), Ordering::Relaxed);
                            self.has_real_gpu_load.store(true, Ordering::Relaxed);
                        }
                    }
                }
                if let Some(temp_f) = nvml_temp_fn {
                    unsafe {
                        let mut tc = 0u32;
                        if temp_f(nvml_dev, 0, &mut tc) == 0 && tc > 0 && tc < 125 {
                            self.gpu_temp_c.store(tc as i32, Ordering::Relaxed);
                            self.has_real_gpu_temp.store(true, Ordering::Relaxed);
                        }
                    }
                }
            }

            // Network throughput
            let (rx, tx) = Self::sample_network_bytes();
            let dt = prev_net_t.elapsed().as_secs_f64().max(0.2);
            let drx = rx.saturating_sub(prev_rx) as f64 / dt / 1024.0;
            let dtx = tx.saturating_sub(prev_tx) as f64 / dt / 1024.0;
            self.down_kbps.store(drx.round() as i32, Ordering::Relaxed);
            self.up_kbps.store(dtx.round() as i32, Ordering::Relaxed);
            prev_rx = rx;
            prev_tx = tx;
            prev_net_t = Instant::now();

            // Lightweight TCP RTT ping to 1.1.1.1:443 every 4s (no raw socket admin perms needed)
            if last_ping_t.elapsed() >= Duration::from_secs(4) {
                last_ping_t = Instant::now();
                let t0 = Instant::now();
                if std::net::TcpStream::connect_timeout(
                    &std::net::SocketAddr::from(([1, 1, 1, 1], 443)),
                    Duration::from_millis(450),
                )
                .is_ok()
                {
                    self.ping_ms
                        .store(t0.elapsed().as_millis() as i32, Ordering::Relaxed);
                }
            }
        }

        unsafe {
            if pdh_query != 0 {
                let _ = PdhCloseQuery(pdh_query);
            }
        }
    }
}
