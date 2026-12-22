# Ultimate AI

**2.0.0:** [What's new and release limits](docs/V2-RELEASE.md) | [2.0 roadmap](docs/V2-ROADMAP.md). This is a source-only release; see the [supported public Compare pair](docs/PUBLIC-COMPARE-ACCEPTANCE.md).

Ultimate AI is a free, open-source multimodal AI framework for Windows. Build it yourself, use your own compatible local models, or contribute new capabilities. It is an independent project, not affiliated with OpenAI. The MIT license covers this source; runtimes, models, and any optional external providers have their own licensing or pricing terms.

## Build and run

Use 64-bit Windows 10 or 11, Windows PowerShell, the .NET Framework 4.x C# compiler, and the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

From the repository root in PowerShell:

```powershell
powershell -NoProfile -File .\build.ps1
& '.\dist\Ultimate AI.exe'
```

If Windows blocks local scripts, review `build.ps1` and use a process-only execution-policy override for that invocation. The build obtains the pinned WebView2 SDK from NuGet when needed; it can also use an extracted copy of SDK 1.0.2903.40 supplied through `-WebView2SdkPath`. The app and its companion files in `dist` should stay together.

### Install a model from Settings

In **Settings > Models**, choose **Install SD 1.5 model** and pick a complete, trusted single-file SD 1.5 checkpoint in `.safetensors` format. The app checks the format and the expected 1.x model shapes, copies it into an empty slot, and keeps your source file. It does not replace an installed model or install the inference runtime. Finish any Studio job first. When installed, select **Stable Diffusion 1.5** in Image Studio.

**Select image checkpoint** uses a compatible SD 1.5/SDXL checkpoint where it already lives, for this session only. It does not install or persist the checkpoint. Chat, Z-Image, Partner vision and Wan still use manual setup below. Reopen Ultimate AI after manual setup.
### Bring your own models and engines

The desktop UI and local storage do not require model downloads. Video Studio uses a separately installed runtime alongside the application; see [Video Studio setup](docs/VIDEO-STUDIO.md). To enable inference, install compatible upstream Windows x64 binaries and model files in the app data directory, `%LOCALAPPDATA%\Ultimate AI`. Retain the accompanying DLLs in each runtime's directory.

| Feature | Runtime / assets |
| --- | --- |
| Chat | `AI\llama-b13559\llama-server.exe` from [llama.cpp](https://github.com/ggml-org/llama.cpp/releases/tag/b13559). Put `Dolphin3.0-Llama3.1-8B-Q4_K_M.gguf` in `AI`, or both `Qwen4-35B-A3B-Uncensored-AD-IQ2_XXS-00001-of-00002.gguf` and `Qwen4-35B-A3B-Uncensored-AD-IQ2_XXS-00002-of-00002.gguf` in `AI\Qwen4-desktop-test`. |
| Partner vision | Uses the same llama.cpp server and the matching Liquid AI files `LFM2.5-VL-1.6B-Q4_K_M.gguf` (730,896,256 bytes) and `mmproj-LFM2.5-VL-1.6b-Q8_0.gguf` (583,109,888 bytes) under `Vision`. Ordinary browser and file commands don't require the vision model. |
| Image Studio | `Image Studio\vulkan-f5917dd\sd-cli.exe` from [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp/releases), plus a compatible GPU driver. For Z-Image-Turbo, place `z_image_turbo-Q6_K.gguf`, `Qwen3-4B-Instruct-2507-Q4_K_M.gguf`, and `ae.safetensors` under `Image Studio\z-image-turbo`. The SD 1.5 preset uses `Image Studio\v1-5-pruned-emaonly.safetensors`. |

Use trusted sources and review the [separate third-party terms](THIRD_PARTY_NOTICES.md) before downloading, using, or redistributing any of those files. Inference and document/image processing are local; downloads and browser actions are not offline. The browser and its sites handle browser data under their own settings.

To configure backups, copy `dist\backup.config.example.json` to `backup.config.json` in the app data directory. Replace the example paths with your own source and output directories. Use a dedicated output folder outside any source directory. Try it on a disposable directory before backing up a real project.

## Release status

| Capability | Status in this source tree |
| --- | --- |
| Desktop shell | WebView2, fullscreen, custom titlebar, notification-area menu, and reduced-motion support. Closing hides the window and stops screen capture and active dictation; Exit from the tray closes the app. |
| Chat, Code Assistant, voice dictation, and projects | Local chat, searchable history, project files and code, offline Windows dictation (if an English recognizer is installed), and configurable directory backups. Bring compatible engines/models for inference. File changes require approval. |
| Image Studio: txt2img, image-to-image edits, history, image comparison and job controls | Separate checkpoints and models, reproducible settings, and compare. Edit preserves the original and writes a new image. Generation requires separately supplied inference dependencies. |
| AI Partner: opt-in live screen capture, ask about the screen, website/search commands, approved clicks and workspace file actions | Press **Ctrl+Space** or start from the AI Partner tab. Type in the floating bar; collapse it to the U without ending capture, or use **Stop** to end it. The local model analyzes the current frame on request. Writes/recycling and supported clicks require approval. No general cross-app autonomy or universal playback. |
| Video Studio: local text-to-video, image-to-video, queue, playback and MP4 export | Source included in this candidate; requires the user-installed [video runtime and weights](docs/VIDEO-STUDIO.md). Compiler, video worker planning, and browser UI/media playback checks passed; see [release notes](RELEASE_NOTES.md) for what still needs end-to-end testing. |

The public release is source-only. It does not contain model weights, executables, private workspaces, chat history, galleries, screen recordings, media demos, personal configuration, or preview installers. Windows or GPU support for a feature is not inferred from a compile check.

## Scope and contributions

This release is an early desktop prototype, not a general-purpose autonomous desktop agent. Vision can miss or misread controls, particularly in games, elevated dialogs, protected windows, and multi-display layouts. Review any proposed action, don't use Partner on sensitive screens, and stop capture when you're finished.

See [CONTRIBUTING](CONTRIBUTING.md) to help and [SECURITY](SECURITY.md) for private vulnerability reporting. The terms for this repository's own source are in [LICENSE](LICENSE).