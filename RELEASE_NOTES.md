# Release notes

**2.0.0:** [What's new and release limits](docs/V2-RELEASE.md) | [2.0 roadmap](docs/V2-ROADMAP.md). This is a source-only release; see the [supported public Compare pair](docs/PUBLIC-COMPARE-ACCEPTANCE.md).

## Current public baseline

- Windows desktop framework: WebView2 application shell, local chat and history, projects and backup configuration.
- Image Studio: generation with user-supplied inference assets, image editing, local render history, comparison and job controls.
- AI Partner: opt-in floating screen-aware interface, ordinary browser commands, and approved workspace or click actions.
- Source-only MIT release. No inference binaries, weights, accounts, personal configurations, gallery images or other private media are shipped.

## This update

- Adds local Wan 2.2 text-to-video and image-to-video. A generated clip is separate from the source image, and recent clips can be played from Video Studio.
- Adds shared rendering queue controls, cancellation, progress indicators and local MP4 export. Supports an optional user-supplied LoRA and a separately selectable experimental Turbo mode.
- Generation is 480p-class at 24 fps. The T2V export controls offer optional upscaling and frame-rate conversion, not native 720p or model-generated 60 fps.
- The separately supplied runtime and pinned base weights are documented in [Video Studio setup](docs/VIDEO-STUDIO.md). No credentials, model weights, runtime binaries or private media/intro are shipped.
- Adds the native titlebar and system tray lifecycle; hiding stops capture and active dictation. Short UI transitions respect reduced motion. Partner reuses unchanged frames in memory without repeatedly encoding them; desktop action scope and approval rules are unchanged.
- Verification: Windows compile, video worker planning, an exact RGB frame-dedup regression, normal and reduced-motion behavior in Chromium, and real Chromium T2V/I2V forms, queue controls, and local MP4 playback with a simulated host bridge and synthetic clip. The video engine also generated a real T2V clip in an installed test environment. That does not verify end-to-end GPU runs on a fresh public checkout; see [proof gates](docs/ROADMAP.md).

- Partner's public scope remains opt-in screen guidance, supported approved clicks, ordinary browser requests, and workspace actions. Existing-tab playback and broader natural language or desktop control experiments in development builds are not included.

- Settings now includes a persistent local SD 1.5 checkpoint installer for an empty slot, an in-place image checkpoint selector, and short manual setup steps for the other model families. The installer does not fetch files, replace models, or install runtimes.
