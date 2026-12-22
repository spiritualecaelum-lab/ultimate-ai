# Public Compare model pair

Release 2.0 enables the exact public pair below, not arbitrary models. The same pinned b13559 local CPU runtime and native per-file approvals must still pass every run. Model weights and the runtime are not bundled or fetched automatically.
- [qwen2.5-0.5b-instruct-q4_k_m.gguf](https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/9217f5db79a29953eb74d5343926648285ec7e67/qwen2.5-0.5b-instruct-q4_k_m.gguf) — publisher Qwen/Qwen2.5-0.5B-Instruct-GGUF, revision 9217f5db79a29953eb74d5343926648285ec7e67, 491400032 bytes, SHA-256 74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db.
- [qwen2.5-1.5b-instruct-q4_k_m.gguf](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/91cad51170dc346986eccefdc2dd33a9da36ead9/qwen2.5-1.5b-instruct-q4_k_m.gguf) — publisher Qwen/Qwen2.5-1.5B-Instruct-GGUF, revision 91cad51170dc346986eccefdc2dd33a9da36ead9, 1117320736 bytes, SHA-256 6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e.

Place the official Windows CPU archive for llama.cpp b13559 in %LOCALAPPDATA%\Ultimate AI\AI as llama-b13559-bin-win-cpu-x64.zip. Its canonical publisher layout and checksum are verified by the app. In Settings > Benchmark, choose the 0.5B file first and 1.5B file second; approve each exact file in the native prompts. The app does not upload their content.

## Recorded acceptance

On Windows the candidate launched with fresh application data. The release-equivalent app then received both native file approvals and completed the four-phase serial Settings sequence with the above pair. Each phase processed 13 input tokens and generated 16. The UI reported a verified sequence and no verified rate figures; no speed ranking is claimed. Worker completion was required by the result gate. This is functional acceptance, not a general model speed benchmark.

Synthetic tests cover disabled state, wrong identity/evidence/role/size, stale tickets, denial retry and quarantine. These do not replace in-app execution, or prove all Windows configurations.

Run node tests/compare-entry.cjs and .\tests\Test-CompareProfile.ps1 -WebView2SdkPath <sdk-root> to repeat offline regressions.
