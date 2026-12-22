//! Named-pipe client for the CrabDesk host.
//!
//! Frames are four little-endian length bytes followed by a UTF-8 JSON body,
//! matching `CrabDesk.Core/SettingsProtocol/SettingsFrameCodec.cs`. Requests and
//! pushed events travel on separate pipes, so slow requests cannot block the
//! event listener.

use std::fs::{File, OpenOptions};
use std::io::{self, Read, Write};
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::Mutex;
use std::time::{Duration, Instant};

use serde_json::{json, Value};

pub const DEFAULT_PIPE: &str = r"\\.\pipe\CrabDesk.Settings.v1";
pub const MAX_FRAME_BYTES: usize = 1024 * 1024;
const CONNECT_TIMEOUT_MS: u32 = 4_000;

#[derive(Debug)]
pub enum PipeError {
    HostNotRunning,
    Io(String),
    Protocol(String),
    Remote(Value),
}

impl std::fmt::Display for PipeError {
    fn fmt(&self, formatter: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self {
            PipeError::HostNotRunning => write!(formatter, "CrabDesk 宿主未运行"),
            PipeError::Io(message) => write!(formatter, "管道通信失败：{message}"),
            PipeError::Protocol(message) => write!(formatter, "协议错误：{message}"),
            PipeError::Remote(error) => write!(formatter, "{error}"),
        }
    }
}

impl std::error::Error for PipeError {}

fn to_io(message: impl Into<String>) -> PipeError {
    PipeError::Io(message.into())
}

/// Requests run on the caller's thread; the mutex keeps one request in flight.
pub struct PipeClient {
    path: String,
    stream: Mutex<Option<File>>,
    next_id: AtomicU64,
}

impl PipeClient {
    pub fn new(path: impl Into<String>) -> Self {
        Self {
            path: path.into(),
            stream: Mutex::new(None),
            next_id: AtomicU64::new(1),
        }
    }

    /// Only reads can be replayed when the server drops the response.
    pub fn call(&self, method: &str, params: Value) -> Result<Value, PipeError> {
        match self.call_once(method, params.clone()) {
            Err(PipeError::Io(_))
                if matches!(method, "hello" | "settings.get" | "desktop.getStatus") =>
            {
                self.reset();
                self.call_once(method, params)
            }
            other => other,
        }
    }

    fn reset(&self) {
        if let Ok(mut guard) = self.stream.lock() {
            *guard = None;
        }
    }

    fn call_once(&self, method: &str, params: Value) -> Result<Value, PipeError> {
        let id = format!("r{}", self.next_id.fetch_add(1, Ordering::Relaxed));
        let request = json!({
            "type": "request",
            "id": id,
            "method": method,
            "params": params,
        });
        let body =
            serde_json::to_vec(&request).map_err(|error| PipeError::Protocol(error.to_string()))?;

        let mut guard = self
            .stream
            .lock()
            .map_err(|_| PipeError::Protocol("管道状态被污染".to_string()))?;
        if guard.is_none() {
            *guard = Some(open_pipe(&self.path, true)?);
        }

        let stream = guard.as_mut().expect("stream was just filled");
        if let Err(error) = write_frame(stream, &body) {
            *guard = None;
            return Err(error);
        }

        let payload = match read_frame(stream) {
            Ok(payload) => payload,
            Err(error) => {
                *guard = None;
                return Err(error);
            }
        };

        let response: Value = serde_json::from_slice(&payload)
            .map_err(|error| PipeError::Protocol(error.to_string()))?;
        if response.get("type").and_then(Value::as_str) != Some("response") {
            return Err(PipeError::Protocol("回复类型不是 response".to_string()));
        }
        if response.get("id").and_then(Value::as_str) != Some(id.as_str()) {
            return Err(PipeError::Protocol("回复 id 与请求不匹配".to_string()));
        }
        if let Some(error) = response.get("error") {
            return Err(PipeError::Remote(error.clone()));
        }

        Ok(response.get("result").cloned().unwrap_or(Value::Null))
    }
}

/// Standalone previews can reconnect. A managed window exits with its host.
pub fn listen_for_events(
    path: String,
    on_event: impl Fn(Value) + Send + 'static,
    on_disconnect: impl Fn() -> bool + Send + 'static,
) {
    std::thread::spawn(move || {
        let mut connecting = Instant::now();
        loop {
            match open_pipe(&path, false) {
                Ok(mut stream) => {
                    while let Ok(payload) = read_frame(&mut stream) {
                        let Ok(value) = serde_json::from_slice::<Value>(&payload) else {
                            break;
                        };
                        on_event(value);
                    }
                    if !on_disconnect() {
                        return;
                    }
                    connecting = Instant::now();
                }
                Err(_) => {
                    // A host that exits during WebView startup may never have had
                    // an event connection on which to send shutdown.
                    if connecting.elapsed() >= Duration::from_secs(10) && !on_disconnect() {
                        return;
                    }
                    std::thread::sleep(Duration::from_millis(1_500));
                }
            }
        }
    });
}

fn open_pipe(path: &str, write: bool) -> Result<File, PipeError> {
    let path = normalize(path);
    if !wait_for_pipe(&path, CONNECT_TIMEOUT_MS) {
        return Err(PipeError::HostNotRunning);
    }

    let result = if write {
        OpenOptions::new().read(true).write(true).open(&path)
    } else {
        OpenOptions::new().read(true).open(&path)
    };

    result.map_err(|error| {
        if error.kind() == io::ErrorKind::NotFound {
            PipeError::HostNotRunning
        } else {
            to_io(error.to_string())
        }
    })
}

/// Accepts either a bare name or a full `\\.\pipe\` path.
fn normalize(path: &str) -> String {
    if path.starts_with(r"\\.\pipe\") || path.starts_with(r"\\?\pipe\") {
        path.to_string()
    } else {
        format!(r"\\.\pipe\{path}")
    }
}

fn write_frame(stream: &mut File, body: &[u8]) -> Result<(), PipeError> {
    if body.is_empty() || body.len() > MAX_FRAME_BYTES {
        return Err(PipeError::Protocol(format!("帧长度 {} 非法", body.len())));
    }

    let mut frame = Vec::with_capacity(4 + body.len());
    frame.extend_from_slice(&(body.len() as u32).to_le_bytes());
    frame.extend_from_slice(body);
    stream
        .write_all(&frame)
        .and_then(|()| stream.flush())
        .map_err(|error| to_io(error.to_string()))
}

fn read_frame(stream: &mut File) -> Result<Vec<u8>, PipeError> {
    let mut header = [0u8; 4];
    stream
        .read_exact(&mut header)
        .map_err(|error| to_io(error.to_string()))?;

    let length = u32::from_le_bytes(header) as usize;
    if length == 0 || length > MAX_FRAME_BYTES {
        return Err(PipeError::Protocol(format!("帧长度 {length} 非法")));
    }

    let mut body = vec![0u8; length];
    stream
        .read_exact(&mut body)
        .map_err(|error| to_io(error.to_string()))?;
    Ok(body)
}

#[link(name = "kernel32")]
extern "system" {
    fn WaitNamedPipeW(name: *const u16, timeout: u32) -> i32;
}

/// Waits until the host publishes the pipe. Fails fast instead of letting the
/// first `open` block forever when the settings window is started alone.
fn wait_for_pipe(path: &str, timeout_ms: u32) -> bool {
    let mut wide: Vec<u16> = path.encode_utf16().collect();
    wide.push(0);
    // SAFETY: `wide` is a NUL-terminated UTF-16 buffer that outlives the call.
    unsafe { WaitNamedPipeW(wide.as_ptr(), timeout_ms) != 0 }
}
