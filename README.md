# Ultimate AI

Ultimate AI is a local-first Windows app for chat, image generation, and screen-aware assistance. It uses C# and WebView2 for the desktop shell and runs inference with local engines. No paid API or account is required for local inference once you supply the engines and models. This is a source release, not an installer with models included.

## What it does

- **Chat and workspaces:** switch between compatible Dolphin and Qwen GGUF setups, search saved conversations, and work with local project files and code. File actions have separate approval controls.
- **Image Studio:** queue or cancel jobs, use model-specific presets, inspect settings for past renders, and compare images. **Edit this photo** uses the selected image as input and saves a separate result rather than overwriting the original. Model and compatible checkpoint selection are separate.
- **AI Partner:** press **Ctrl+Space** while Ultimate AI is running, or select **AI Partner → Start**. The glass overlay accepts text and shows replies without bringing the main app to the foreground. Collapse it to the draggable U to get it out of the way. A lit U means capture is active; collapsing the bar does not stop capture. Use **Stop** or **Ctrl+Space** again to stop. Capture is opt-in. The local vision model interprets the current screen when you send a request; it isn't a continuous vision inference stream and frames are not added to a screenshot history.
- **Partner tools:** open ordinary websites, search with the default browser, and perform supported actions such as confirmed clicks. Choose a workspace to list, read, create, replace, append to, or recycle supported text files. Write and recycle actions require confirmation. Type `help` in the Partner bar to see available commands.
- **Projects:** configure a local backup workflow for directories you choose. Gaming mode and model-unload controls help manage contention for system resources; performance depends on the model, drivers, and hardware.

## Build and run

Use 64-bit Windows 10 or 11, Windows PowerShell, the .NET Framework 4.x C# compiler, and the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

From the repository root in PowerShell:

```powershell
powershell -NoProfile -File .\build.ps1
& '.\dist\Ultimate AI.exe'
```

If Windows blocks local scripts, review `build.ps1` and use a process-only execution-policy override for that invocation. The build obtains the pinned WebView2 SDK from NuGet when needed; it can also use an extracted copy of SDK 1.0.2903.40 supplied through `-WebView2SdkPath`. The app and its companion files in `dist` should stay together.

### Bring your own models and engines

The desktop UI and local storage do not require model downloads. To enable inference, install compatible upstream Windows x64 binaries and model files in the app data directory, `%LOCALAPPDATA%\Ultimate AI`. Retain the accompanying DLLs in each runtime's directory.

| Feature | Runtime / assets |
| --- | --- |
| Chat | `AI\llama-b13559\llama-server.exe` from [llama.cpp](https://github.com/ggml-org/llama.cpp/releases/tag/b13559). Put `Dolphin3.0-Llama3.1-8B-Q4_K_M.gguf` in `AI`, or both `Qwen4-35B-A3B-Uncensored-AD-IQ2_XXS-00001-of-00002.gguf` and `Qwen4-35B-A3B-Uncensored-AD-IQ2_XXS-00002-of-00002.gguf` in `AI\Qwen4-desktop-test`. |
| Partner vision | Uses the same llama.cpp server and the matching Liquid AI files `LFM2.5-VL-1.6B-Q4_K_M.gguf` (730,896,256 bytes) and `mmproj-LFM2.5-VL-1.6b-Q8_0.gguf` (583,109,888 bytes) under `Vision`. Ordinary browser and file commands don't require the vision model. |
| Image Studio | `Image Studio\vulkan-f5917dd\sd-cli.exe` from [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp/releases), plus a compatible GPU driver. For Z-Image-Turbo, place `z_image_turbo-Q6_K.gguf`, `Qwen3-4B-Instruct-2507-Q4_K_M.gguf`, and `ae.safetensors` under `Image Studio\z-image-turbo`. The SD 1.5 preset uses `Image Studio\v1-5-pruned-emaonly.safetensors`. |

Use trusted sources and review the [separate third-party terms](THIRD_PARTY_NOTICES.md) before downloading, using, or redistributing any of those files. Inference and document/image processing are local; downloads and browser actions are not offline. The browser and its sites handle browser data under their own settings.

To configure backups, copy `dist\backup.config.example.json` to `backup.config.json` in the app data directory. Replace the example paths with your own source and output directories. Use a dedicated output folder outside any source directory. Try it on a disposable directory before backing up a real project.

## Scope and contributions

This release is an early desktop prototype, not a general-purpose autonomous desktop agent. Vision can miss or misread controls, particularly in games, elevated dialogs, protected windows, and multi-display layouts. Review any proposed action, don't use Partner on sensitive screens, and stop capture when you're finished.

See [CONTRIBUTING](CONTRIBUTING.md) to help and [SECURITY](SECURITY.md) for private vulnerability reporting. The terms for this repository's own source are in [LICENSE](LICENSE).