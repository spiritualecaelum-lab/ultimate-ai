# Release Checklist

## 1. Layout validation

Run the build with the optional validation switch:

```powershell
powershell -NoProfile -File .\build.ps1 -ValidateReleaseLayout
```

Or run the standalone offline, read-only checker against a `dist` directory:

```powershell
powershell -NoProfile -File .\Test-ReleaseLayout.ps1 -DistPath .\dist
```

- **Fail (exit code 1, `[FAIL]`):** A required file is missing, a forbidden file is present (model weights, logs, secrets, or real local configs matched by filename), a symlink/reparse point is detected, or a relative `ui/index.html` script/stylesheet reference is unsafe or missing. Fix all errors before releasing.
- **Pass (exit code 0):** The expected public `dist` layout and filename checks succeeded without executing package files or using the network. A pass does not prove runtime behavior, WebView2 rendering, or GPU support.

## 2. Manual smoke check

On a clean 64-bit Windows 10/11 machine with the WebView2 Runtime, launch `.\dist\Ultimate AI.exe`. Confirm the desktop shell opens cleanly, then manually verify the existing model/runtime workflow (including **Settings > Models** or separately supplied runtimes in `%LOCALAPPDATA%\Ultimate AI`).

## 3. Portability check

Keep `dist\Ultimate AI.exe` together with its companion DLLs, scripts, example config, and `ui` folder. Copy the folder to another location and confirm it still starts with no hardcoded path issues.

## 4. Public release hygiene

Never publish model weights, third-party executables, private workspaces, chat history, galleries, screen recordings, logs, secrets, or personal configs (such as `backup.config.json`).

## 5. Reporting

Record only the actual checks performed and their results. Do not claim any V2 or live test passed unless it was actually run.
