# Ultimate AI 2.0.0

Ultimate AI is a local-first, open-source Windows app for chat, documents, code, images, and video. Model weights and inference runtimes are supplied separately. It is not an OpenAI product.

## What's new

- **Windows experience:** a redesigned mint-on-navy interface, consistent hover and focus states, reduced-motion support, cleaner labels, a visible version number, and clearer tray behavior. Startup can stay in the tray.
- **Model setup:** Settings separates installation, runtime readiness, model compatibility, memory estimates, and checksum status. The setup guide explains model families before giving examples. It does not claim that every checkpoint or adapter is interchangeable.
- **Image and Video Studios:** the render queue serializes image and video jobs. Video Studio starts from text; Image Studio keeps the source-image animation action and asks for a compatible render profile before queueing. Output locations are separate. Higher resolution and frame-rate export choices may be upscaling or frame-rate conversion, not native generation.
- **Prompts, documents, and code:** clearer recent and saved prompts; local document selection and review; read-only suggestions for a chosen source file. Do not treat generated suggestions as applied edits.
- **Compare:** local two-model benchmark work adds per-run approval, serial cold/warm runs, and checks that avoid reporting a misleading speed winner when workloads differ. Compare is enabled for the two exact published checkpoints in the [public pair guide](PUBLIC-COMPARE-ACCEPTANCE.md). Other models are not eligible. The real four-phase sequence passed, but rate figures were not verified, so no speed ranking is claimed.
- **Consent and local boundaries:** native approval styling matches the app. Keep file approvals meaningful and transient, and keep Partner tied to the active session and the approved target.

## Package contents

This tag publishes source, documentation and generic assets under the repository license. Inference weights, runtimes, private settings and media are not bundled. Follow the [build and setup guide](../README.md) to supply compatible local models. The final source release is tagged v2.0.0.

## Verification and release limits

The audited source builds with the public Windows build script. Package layout and asset checks, packaged JavaScript syntax, local entry origin validation, the fail-closed public Compare gate, and 12 export-option fixtures passed. The candidate opened on Windows with fresh application data; the release-equivalent Settings Compare run completed all four phases with the verified public pair. Final source was rebuilt after setting the production version. This is not a guarantee of inference across every computer, model, or runtime. Image and video engines require separately supplied compatible local assets. See the [roadmap](V2-ROADMAP.md).
