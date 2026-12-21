# Local Video Studio setup

The source contains the Video Studio interface and job bridge, not an installer, Python runtime, ComfyUI, codecs, model weights, user content, or any bundled custom LoRA. No app account is needed. The app does not download the optional runtime or models.

## Runtime and model layout

1. Build Ultimate AI using the README. Obtain the complete, official [ComfyUI v0.49.0 NVIDIA portable release](https://github.com/Comfy-Org/ComfyUI/releases/tag/v0.49.0) separately. The reference archive SHA-256 is e9b0c0ca2cb171082f814489e106e377aaa20034aa3a9acb3ffd32667e95405d. Make sure the actual asset and checksum match before you extract it, and check its terms.
2. Place the portable runtime contents under VideoRuntime beside Ultimate AI.exe in the build output. Keep the complete runtime structure. The app expects VideoRuntime/python_embeded/python.exe and VideoRuntime/ComfyUI/. Do not start a ComfyUI server or add custom nodes for this feature.
3. Put the user-downloaded model files in VideoRuntime/ComfyUI/models using the table. The checked-in release companion src/wan.json provides exact publisher revisions and SHA-256 values; the worker refuses weights that do not match them.

| File | Under VideoRuntime/ComfyUI/models |
| --- | --- |
| wan2.2_ti2v_5B_fp16.safetensors | diffusion_models/ |
| wan2.2_vae.safetensors | vae/ |
| umt5_xxl_fp8_e4m3fn_scaled.safetensors | text_encoders/ |
| Wan22_TI2V_5B_Turbo_lora_rank_64_fp16.safetensors (optional experimental preset) | loras/ |

The three base files are roughly 18.2 GB combined, before the runtime. See the [official Wan 2.2 workflow and inputs](https://docs.comfy.org/tutorials/video/wan/wan2_2#wan2-2-ti2v-5b-hybrid-version-workflow-example) for publisher links. The reference portable stack uses Python 3.13.14, PyTorch 2.14.1+cu130, PyAV 19.0.2 with H.264 (libx264) available, and safetensors 0.8.0. Runtime compatibility depends on your driver, settings and hardware. See [Third-party notices](../THIRD_PARTY_NOTICES.md).

## Optional user-supplied LoRA

Use a compatible Wan 2.2 TI2V‑5B safetensors file from a trusted source, with rights to use it. Put it in VideoRuntime/ComfyUI/models/loras/. Copy video-adapter.example.json from this docs directory to VideoRuntime/video-adapter.json next to the install's ComfyUI and python_embeded directories. Replace the illustrative filename and the all-zero placeholder with the actual base name and lowercase SHA-256. The adapter option appears when the configuration and filename are valid; the full checksum is checked only when the job runs. Custom and Turbo modes are separate and do not stack. No LoRA is required for base generation.

## Use and limits

- Text-to-video: select Video Studio, describe the scene and motion, then queue a clip. Image-to-video: select a supported image in Image Studio and choose Animate this image. The source remains unchanged.
- Generation is 480p-class, 24 fps. The T2V form's 720p selection is a 1.5× upscale; 30/60 fps are export rates made by blending existing source frames. They are not native 720p generation, optical-flow interpolation, or additional generated frames. MP4 output is silent.
- Initial lengths use 49 or 81 source frames. Image-to-video currently exports at its 480p-class, 24 fps defaults and reframes the source into landscape, square, or portrait.
- Image and video jobs share one queue. Gaming mode excludes video renders; Stop cancels the active render. A canceled or failed encode is not presented as a completed clip. Use the recent-clips list to play generated MP4s and Open video folder to find them.
- The worker uses named local files and bundled ComfyUI library APIs, not a workflow server. The app keeps generation local, disables ComfyUI custom nodes and does not upload inputs through the video bridge. Installing code and downloading models involve their separate services and terms.
