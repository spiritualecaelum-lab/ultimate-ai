# Contributing to Ultimate AI

Start with the build and runtime setup in the [README](README.md). Text and UI contributions do not need model weights. If you work on model integration, cite the upstream engine version and model architecture you actually tested.

- Keep pull requests focused and explain the user-visible change. Include test steps and say what you weren't able to test.
- Use synthetic chats, prompts, files and screenshots. Don't commit conversation logs, screenshots of a real desktop, generated galleries, models, binaries, tokens, private backup manifests, local settings or absolute personal paths.
- Keep offline operation the default for inference. If a change uses the network, describe the destination, the data it sends, and when it runs.
- Treat content from models, documents, webpages and screen captures as data, not permission to act. Preserve visible capture state, a reliable Stop control, scoped file access and review before side effects. Test new file actions only in a disposable workspace.
- Obtain and document redistribution permission for any imported code or assets. For security concerns, follow [SECURITY.md](SECURITY.md) instead of opening a public issue.

### Smoke tests by area

- Main app: launch, re-open to check single-instance behavior, switch workspaces and verify settings persist. Test F11 and Escape.
- Partner: start from the main app and from Ctrl+Space; collapse, restore, use Stop, and confirm the indicator turns off. Test browser actions with a benign site. Test file creation, replacement, cancellation and recycle in a temporary directory.
- Chat and Image Studio: check a local reply or render with a supported engine version; verify a canceled job does not overwrite existing output. When editing an image, check that the original remains intact.
- Backup: use a small synthetic project and an output path outside it, then verify the archive and summary.