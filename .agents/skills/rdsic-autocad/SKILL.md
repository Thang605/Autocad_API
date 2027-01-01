---
name: rdsic-autocad
description: Use when connecting to, checking, or operating the installed RDSIC AutoCAD MCP 3.2.0 through Antigravity, especially when the server is missing, shows the wrong tool count, reports a missing operation, or must be kept separate from Civil 3D.
---

# RDSIC AutoCAD MCP

## Purpose

Use the installed RDSIC AutoCAD MCP server for AutoCAD 2027 through Antigravity. The server is registered globally as `rdsic-autocad` and launches:

```text
D:\RDSIC_MCP\autocad\.venv\Scripts\python.exe
-I -B -X utf8
C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API\scripts\mcp\rdsic_autocad.py
```

Expected tools:

- `annotation`
- `block`
- `drawing`
- `entity`
- `layer`
- `pid`
- `system`
- `view`
- `rdsic_runtime` (read-only diagnostic)

## Safety boundary

1. Do not assume an open AutoCAD window is the intended drawing.
2. Before reading a drawing, identify the exact AutoCAD process and full DWG path when multiple drawings or sessions exist.
3. Treat `drawing`, `entity`, `layer`, `block`, `annotation`, and `system` operations as potentially mutating unless the operation is explicitly documented as read-only.
4. Never use `system(operation="execute_lisp")`, `drawing(open|save|create)`, or entity modification operations during a connectivity check.
5. Do not use this server as a substitute for the Civil 3D bridge. For Civil 3D alignment, corridor, surface, section, profile, or bridge work, use `rdsic-civil3d` and its Civil 3D procedure.
6. Never copy credentials, tokens, IPC receipts, or raw CAD logs into chat, Git, or project documentation.

## First connection check

Use the no-argument diagnostic first:

```text
rdsic_runtime()
```

Expected result fields:

```json
{
  "runtime_ok": true,
  "version": "3.2.0",
  "backend_env": "file_ipc",
  "build_match": true,
  "cad_checked": false
}
```

`rdsic_runtime` only checks the installed Python module, loaded build, and backend environment. It does **not** prove that AutoCAD is open or that a particular DWG is selected.

## If the server is missing from Antigravity

1. Check the global file `%USERPROFILE%\\.gemini\\config\\mcp_config.json`.
2. Confirm that `mcpServers` contains `rdsic-autocad` without deleting `autocad-mcp` or `rdsic-civil3d`.
3. Confirm the command points to `D:\\RDSIC_MCP\\autocad\\.venv\\Scripts\\python.exe` and the final argument points to `scripts\\mcp\\rdsic_autocad.py`.
4. Validate the JSON and run the installed launcher test before changing anything else.
5. Restart Antigravity or use its MCP Manager restart action. A running session may cache the previous tool list.
6. After reload, expect three server entries: `autocad-mcp`, `rdsic-civil3d`, and `rdsic-autocad`.

Do not create a second server entry with a similar name and do not replace the existing AutoCAD or Civil 3D servers.

## Required argument shape

The `system` tool requires `operation`:

```json
{"operation":"runtime"}
```

A call with `{}` is invalid and returns `systemArguments: operation Field required`. Do not retry malformed calls repeatedly; correct the argument shape first.

Safe read-only runtime call:

```json
{"operation":"runtime"}
```

Potentially stateful calls such as `status`, `health`, `get_backend`, `init`, and `worker` require a known target and appropriate procedure. Do not use them merely to make the server appear connected.

## Failure handling

- `Unknown tool: rdsic_runtime`: Antigravity has cached the old server process; restart or restart the MCP entry.
- `operation Field required`: the client omitted the required `operation`; send the documented object shape.
- `no AutoCAD window found`: do not infer that AutoCAD is closed. Confirm the actual product/window title and DWG separately.
- `different_build` or `loaded_disk_mismatch`: stop and do not send CAD commands; restart the server and recheck the installed package.
- `pending` or `handoff`: preserve the queue state and do not replay, cancel, or delete receipts without the dedicated reconciliation procedure.
- Multiple AutoCAD/Civil 3D sessions: stop until the intended process and DWG are uniquely identified.

## Verification checklist

Before reporting success, verify all of the following:

- The global MCP JSON parses.
- `rdsic-autocad` points to the installed RDSIC Python and launcher.
- `rdsic_runtime()` returns `runtime_ok: true` and `build_match: true`.
- The original eight tools remain available.
- No drawing mutation was sent during the connectivity check.
- Antigravity was restarted or the MCP entry was explicitly restarted if the old tool list was cached.
