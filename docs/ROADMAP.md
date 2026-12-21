# Roadmap and release gates

This is a plan, not a feature announcement. Shipping dates and hardware performance are not assumed. The video framework is staged in the source candidate; hardware and end-to-end acceptance vary by build and must be shown independently.

| Phase | Goal | Release evidence |
| --- | --- | --- |
| 0. Framework | Rebuild Windows app from the allowlisted source; keep model files and all private media/data outside the repository. | Clean source inventory; Windows compiler and pinned SDK check; app startup with no models configured; no disabled features falsely reported available. |
| 1. Video backend | Explicit user-supplied local video backend and compatible models. Add typed text-to-video and image-to-video jobs with source preservation, queue, cancellation and progress. | Loopback request contract tests, incompatible/missing model checks, cancellation and recovery checks, one short real T2V and I2V run via the public app entry point with synthetic inputs. |
| 2. Video Studio UX | Preview/export standard local video separately from chat and image history; communicate setup and limits clearly. | Playable export; no overwrite of source; no private data in logs, examples, thumbnails or archives; approved bare-install documentation and a source-only release. Optional speed or other adapters are out of baseline unless separately verified. |
| 3. Partner reliability | Improve routine typed intents and task-specific verification. Allow only explicit, supported targets and actions; stop when the target changes. | Fixture tests plus supported-app live tests showing that results were verified and Stop/cancel work. A model's guess or an input acknowledgement is not proof of success. |
| 4. Partner guidance and video quality | Explore opt-in context and a non-acting Guide mode. Evaluate native higher-resolution generation, better motion interpolation, masks and integrations separately; none is a release promise. Keep fast direct commands separate from slower planning. | Bounded local-only defaults, no retained frames by default, verified interruption and disclosure, and measured p50/p95 latencies on a supported Windows test machine. |

## Separate local video dependencies

- The first candidate backend is [ComfyUI](https://github.com/Comfy-Org/ComfyUI), installed by the user; the app starts a local worker process without a server. It is not bundled or vendored.
- The candidate base is [Wan 2.2 TI2V-5B](https://huggingface.co/Wan-AI/Wan2.2-TI2V-5B) with the compatible VAE and text encoder described by the [official ComfyUI workflow](https://docs.comfy.org/tutorials/video/wan/wan2_2#wan2-2-ti2v-5b-hybrid-version-workflow-example). The model files and optional adapters have their own terms and are not part of this source tree.
- The app must not launch arbitrary workflow/script downloads, external providers, or unknown custom nodes. Use a user-approved separate local setup and supported workflows. Check exact version, file integrity and terms before use; performance depends on settings, GPU, drivers and memory.
