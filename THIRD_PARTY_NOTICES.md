# Third-party notices and model terms

The project's source license does not relicense third-party software, model weights, executables, optional downloads, or assets. This source release does not include third-party inference binaries or model weights. The build acquires the WebView2 SDK as a separately licensed dependency; see the applicable package terms before distributing compiled output.

| Component | Origin and license information |
| --- | --- |
| Microsoft Edge WebView2 SDK / Runtime | See [Microsoft's WebView2 distribution guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution) and the [pinned SDK package](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2903.40) for applicable license and redistribution terms. |
| llama.cpp | Optional local inference engine. See the [upstream MIT license](https://github.com/ggml-org/llama.cpp/blob/master/LICENSE) and the notices for the binary or source you use. |
| stable-diffusion.cpp | Optional local image engine. See the [upstream MIT license](https://github.com/leejet/stable-diffusion.cpp/blob/master/LICENSE) and the notices for the binary or source you use. |
| Z-Image-Turbo | The [upstream model card](https://huggingface.co/Tongyi-MAI/Z-Image-Turbo) identifies the base model as Apache-2.0. That does not establish the terms of a third-party fine-tune, its encoder, or every packaged checkpoint. |
| Local chat, vision, and other image models | Review the publisher terms and every applicable base-model license for your exact Dolphin, Qwen, Liquid AI, Stable Diffusion, encoder, projector, VAE, or custom checkpoint files. Quantization and conversion do not remove upstream obligations. |

Download these dependencies separately. Do not add a model file to this repository or redistribute an executable bundle without reviewing the terms and including the required notices.