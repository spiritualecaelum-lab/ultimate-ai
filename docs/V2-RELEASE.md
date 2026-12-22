# Ultimate AI 2.0.0-rc.1

Ultimate AI is a local-first, open-source Windows app for chat, documents, code, images, and video. Model weights and inference runtimes are supplied separately. It is not an OpenAI product.

## What's new

- **Windows experience:** a redesigned mint-on-navy interface, consistent hover and focus states, reduced-motion support, cleaner labels, a visible version number, and clearer tray behavior. Startup can stay in the tray.
- **Model setup:** Settings separates installation, runtime readiness, model compatibility, memory estimates, and checksum status. The setup guide explains model families before giving examples. It does not claim that every checkpoint or adapter is interchangeable.
- **Image and Video Studios:** the render queue serializes image and video jobs. Video Studio starts from text; Image Studio keeps the source-image animation action and asks for a compatible render profile before queueing. Output locations are separate. Higher resolution and frame-rate export choices may be upscaling or frame-rate conversion, not native generation.
- **Prompts, documents, and code:** clearer recent and saved prompts; local document selection and review; read-only suggestions for a chosen source file. Do not treat generated suggestions as applied edits.
- **Compare:** local two-model benchmark work adds per-run approval, serial cold/warm runs, and checks that avoid reporting a misleading speed winner when workloads differ. Compare is not enabled in this public candidate: it has no qualified default pair. The private diagnostic was not evidence of arbitrary-pair or full public in-app support.
- **Consent and local boundaries:** native approval styling matches the app. Keep file approvals meaningful and transient, and keep Partner tied to the active session and the approved target.

## Package contents

This tag publishes source, documentation and generic assets under the repository license. Inference weights, runtimes, private settings and media are not bundled. Follow the [build and setup guide](../README.md) to supply compatible local models. The stable main branch is unchanged.

## Verification and release limits

The audited source builds with the public Windows build script. Package layout and asset checks, packaged JavaScript syntax, local entry origin validation, the disabled public Compare default, and 12 export-option fixtures passed. A first launch on a clean Windows profile and end-to-end inference against this exact public build have not been verified. This is a release candidate, not final 2.0. See the [roadmap](V2-ROADMAP.md).
