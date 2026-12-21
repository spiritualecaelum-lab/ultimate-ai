# Third-party notices and model terms

The project's source license does not relicense third-party software, model weights, executables, optional downloads, or assets. This source release does not include third-party inference binaries or model weights. The build acquires the WebView2 SDK as a separately licensed dependency; see the applicable package terms before distributing compiled output.

| Component | Origin and license information |
| --- | --- |
| Microsoft Edge WebView2 SDK / Runtime | See [Microsoft's WebView2 distribution guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution) and the [pinned SDK package](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2903.40) for applicable license and redistribution terms. |
| llama.cpp | Optional local inference engine. See the [upstream MIT license](https://github.com/ggml-org/llama.cpp/blob/master/LICENSE) and the notices for the binary or source you use. |
| stable-diffusion.cpp | Optional local image engine. See the [upstream MIT license](https://github.com/leejet/stable-diffusion.cpp/blob/master/LICENSE) and the notices for the binary or source you use. |
| Z-Image-Turbo | The [upstream model card](https://huggingface.co/Tongyi-MAI/Z-Image-Turbo) identifies the base model as Apache-2.0. That does not establish the terms of a third-party fine-tune, its encoder, or every packaged checkpoint. |
| Local chat, vision, and other image models | Review the publisher terms and every applicable base-model license for your exact Dolphin, Qwen, Liquid AI, Stable Diffusion, encoder, projector, VAE, or custom checkpoint files. Quantization and conversion do not remove upstream obligations. |

| ComfyUI (optional; not bundled) | Optional separately installed video runtime. See the [upstream GPL-3.0 license](https://github.com/Comfy-Org/ComfyUI/blob/master/LICENSE). No ComfyUI source, binary bundle or copied workflow is shipped here. |
| Wan 2.2 TI2V-5B and compatible VAE (optional; not bundled) | See [Wan-AI's upstream Apache-2.0 model card](https://huggingface.co/Wan-AI/Wan2.2-TI2V-5B) and the [ComfyUI repackaged model card](https://huggingface.co/Comfy-Org/Wan-2.2). Verify the terms for the exact distributed or converted files. |
| UMT5 XXL (optional; not bundled) | See [Google's Apache-2.0 model card](https://huggingface.co/google/umt5-xxl) and the publisher of your exact encoder conversion. |
| Optional video adapters (not included) | Independently sourced and selected by the user. Terms and any license restrictions depend on the exact model and version; the project does not redistribute or relicense them. |
| Embedded Python, PyTorch, PyAV/FFmpeg and safetensors (optional; not bundled) | Review [Python licensing](https://docs.python.org/3/license.html), [PyTorch licensing](https://github.com/pytorch/pytorch/blob/main/LICENSE), [PyAV licensing](https://github.com/PyAV-Org/PyAV/blob/master/LICENSE.txt), [FFmpeg license considerations](https://ffmpeg.org/legal.html), and [safetensors licensing](https://github.com/huggingface/safetensors/blob/main/LICENSE). Codec-enabled binaries and vendor GPU components may have separate terms. |

Download these dependencies separately. Do not add a model file to this repository or redistribute an executable bundle without reviewing the terms and including the required notices.