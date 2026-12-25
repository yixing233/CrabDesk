#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod pipe;

use serde_json::{json, Value};
use std::sync::Arc;
use tauri::{Emitter, Manager, State, WebviewWindow};

type Client = Arc<pipe::PipeClient>;

fn pipe_name() -> String {
    std::env::var("CRABDESK_SETTINGS_PIPE").unwrap_or_else(|_| pipe::DEFAULT_PIPE.to_string())
}

fn managed() -> bool {
    std::env::var_os("CRABDESK_SETTINGS_MANAGED").is_some()
}

async fn request(client: State<'_, Client>, method: &str, params: Value) -> Result<Value, Value> {
    let client = Arc::clone(client.inner());
    let method = method.to_owned();
    tauri::async_runtime::spawn_blocking(move || client.call(&method, params))
        .await
        .map_err(|error| json!({ "code": "internalError", "message": error.to_string() }))?
        .map_err(|error| match error {
            pipe::PipeError::Remote(details) => details,
            other => json!({ "code": "connectionError", "message": other.to_string() }),
        })
}

#[tauri::command]
async fn settings_hello(app: tauri::AppHandle, client: State<'_, Client>) -> Result<Value, Value> {
    let hello = request(client, "hello", json!({ "protocolVersions": [1] })).await;
    if managed() && hello.is_err() {
        app.exit(1);
    }
    hello
}

#[tauri::command]
async fn settings_window_ready(
    app: tauri::AppHandle,
    client: State<'_, Client>,
    protocol_version: u32,
) -> Result<(), Value> {
    if managed() {
        let result = request(
            client,
            "window.ready",
            json!({
                "pid": std::process::id(), "protocolVersion": protocol_version
            }),
        )
        .await;
        if let Err(error) = result {
            app.exit(1);
            return Err(error);
        }
    }
    Ok(())
}

#[tauri::command]
async fn settings_window_present(
    window: WebviewWindow,
    client: State<'_, Client>,
    request_id: u64,
    page: String,
) -> Result<(), Value> {
    let window_error =
        |error: tauri::Error| json!({ "code": "windowError", "message": error.to_string() });
    if window.is_minimized().map_err(window_error)? {
        window.unminimize().map_err(window_error)?;
    }
    window.show().map_err(window_error)?;
    window.set_focus().map_err(window_error)?;
    // The setters enqueue work on the window thread. Read the resulting native
    // state before telling the host it can cancel the presentation timeout.
    if !window.is_visible().map_err(window_error)? || window.is_minimized().map_err(window_error)? {
        return Err(json!({ "code": "windowError", "message": "设置窗口未能恢复显示。" }));
    }
    request(
        client,
        "window.presented",
        json!({
            "pid": std::process::id(), "requestId": request_id, "page": page
        }),
    )
    .await?;
    Ok(())
}

#[tauri::command]
async fn settings_open_legacy(client: State<'_, Client>, page: String) -> Result<(), Value> {
    request(client, "window.openLegacy", json!({ "page": page })).await?;
    Ok(())
}

#[tauri::command]
async fn settings_get(client: State<'_, Client>) -> Result<Value, Value> {
    request(client, "settings.get", json!({})).await
}

#[tauri::command]
async fn settings_workspace(
    client: State<'_, Client>,
    method: String,
    params: Value,
) -> Result<Value, Value> {
    if !matches!(
        method.split_once('.'),
        Some((
            "boxes"
                | "widgets"
                | "backup"
                | "about"
                | "operation"
                | "diagnostics"
                | "organization"
                | "ai",
            _
        ))
    ) {
        return Err(json!({ "code": "unsupportedMethod", "message": "不支持的管理操作。" }));
    }
    request(client, &method, params).await
}

macro_rules! patch_command {
    ($command:ident, $method:literal) => {
        #[tauri::command]
        async fn $command(
            client: State<'_, Client>,
            patch: Value,
            expected_revision: Option<i64>,
        ) -> Result<Value, Value> {
            request(
                client,
                $method,
                json!({ "patch": patch, "expectedRevision": expected_revision }),
            )
            .await
        }
    };
}

patch_command!(settings_set_general, "settings.setGeneral");
patch_command!(settings_set_hotkeys, "settings.setHotkeys");
patch_command!(settings_set_backup, "settings.setBackup");
patch_command!(settings_set_updates, "settings.setUpdates");
patch_command!(settings_set_box_surface, "settings.setBoxSurface");
patch_command!(settings_set_title_bar, "settings.setTitleBar");
patch_command!(settings_set_icons, "settings.setIcons");
patch_command!(
    settings_set_desktop_icon_label,
    "settings.setDesktopIconLabel"
);
patch_command!(settings_set_icon_skin, "settings.setIconSkin");
patch_command!(
    settings_reset_appearance_group,
    "settings.resetAppearanceGroup"
);
patch_command!(
    settings_set_widget_appearance,
    "settings.setWidgetAppearance"
);

#[tauri::command]
async fn settings_reset_appearance(
    client: State<'_, Client>,
    expected_revision: Option<i64>,
) -> Result<Value, Value> {
    request(
        client,
        "settings.resetAppearance",
        json!({ "expectedRevision": expected_revision }),
    )
    .await
}

#[tauri::command]
async fn desktop_get_status(client: State<'_, Client>) -> Result<Value, Value> {
    request(client, "desktop.getStatus", json!({})).await
}

#[tauri::command]
async fn desktop_reconnect(client: State<'_, Client>) -> Result<Value, Value> {
    request(client, "desktop.reconnect", json!({})).await
}

#[tauri::command]
async fn desktop_set_paused(client: State<'_, Client>, paused: bool) -> Result<Value, Value> {
    request(client, "desktop.setPaused", json!({ "paused": paused })).await
}

fn frontend_event(payload: &Value) -> Option<(&'static str, &Value)> {
    if payload.get("type")?.as_str()? != "event" {
        return None;
    }
    let event = match payload.get("event")?.as_str()? {
        "settings.changed" => "settings://changed",
        "desktop.changed" => "settings://desktop",
        "workspace.changed" => "settings://workspace",
        "navigate" => "settings://navigate",
        _ => return None,
    };
    Some((event, payload.get("data")?))
}

fn main() {
    let name = pipe_name();
    let events = format!("{name}.events");

    tauri::Builder::default()
        .manage(Arc::new(pipe::PipeClient::new(name)))
        .setup(move |app| {
            let handle = app.handle().clone();
            let owner = handle.clone();
            let hosted = managed();
            if !hosted {
                if let Some(window) = app.get_webview_window("main") {
                    window.show()?;
                }
            }
            pipe::listen_for_events(
                events.clone(),
                move |payload| {
                    if payload["type"] == "event" && payload["event"] == "shutdown" && hosted {
                        handle.exit(0);
                    } else if let Some((event, data)) = frontend_event(&payload) {
                        let _ = handle.emit(event, data);
                    }
                },
                move || {
                    if hosted {
                        owner.exit(0);
                    }
                    !hosted
                },
            );
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            settings_hello,
            settings_window_ready,
            settings_window_present,
            settings_open_legacy,
            settings_get,
            settings_workspace,
            settings_set_widget_appearance,
            settings_set_general,
            settings_set_hotkeys,
            settings_set_backup,
            settings_set_updates,
            settings_set_box_surface,
            settings_set_title_bar,
            settings_set_icons,
            settings_set_desktop_icon_label,
            settings_set_icon_skin,
            settings_reset_appearance,
            settings_reset_appearance_group,
            desktop_get_status,
            desktop_reconnect,
            desktop_set_paused
        ])
        .run(tauri::generate_context!())
        .expect("CrabDesk 设置窗口启动失败");
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn forwards_only_the_data_under_the_frontend_event_name() {
        for (wire, frontend) in [
            ("settings.changed", "settings://changed"),
            ("desktop.changed", "settings://desktop"),
            ("workspace.changed", "settings://workspace"),
            ("navigate", "settings://navigate"),
        ] {
            let data = json!({ "revision": 15 });
            let frame = json!({ "type": "event", "event": wire, "data": data });
            assert_eq!(frontend_event(&frame), Some((frontend, &data)));
        }
        assert!(frontend_event(&json!({ "type": "response", "result": {} })).is_none());
    }
}
