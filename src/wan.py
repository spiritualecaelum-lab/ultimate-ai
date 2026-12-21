"""One job on stdin, no HTTP server or custom nodes."""
import gc
import hashlib
import io
import json
import os
import re
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent
COMFY = ROOT / "VideoRuntime" / "ComfyUI"
MANIFEST = json.loads((ROOT / "wan.json").read_text(encoding="utf-8-sig"))
WIRE = sys.stdout


def report(message):
    print("WAN " + message, file=WIRE, flush=True)


def verify(path, expected):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        while chunk := stream.read(8 << 20):
            digest.update(chunk)
    if digest.hexdigest() != expected:
        raise ValueError("Hash mismatch")


def user_adapter():
    config = ROOT / "VideoRuntime" / "video-adapter.json"
    if config.resolve() != config or not config.is_file() or config.stat().st_size > 4096:
        raise ValueError("Missing or invalid local video adapter configuration")
    spec = json.loads(config.read_text(encoding="utf-8-sig"))
    if not isinstance(spec, dict) or set(spec) != {"filename", "sha256"}:
        raise ValueError("Invalid local video adapter fields")
    name, digest = spec["filename"], spec["sha256"]
    if (not isinstance(name, str) or not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]{0,100}\.safetensors", name)
            or not isinstance(digest, str) or not re.fullmatch(r"[a-f0-9]{64}", digest)):
        raise ValueError("Expected a local safetensors filename and lowercase SHA-256")
    return "local adapter", name, digest


def plan(job):
    required={"mode","prompt","negative","frames","seed","output"}
    if not isinstance(job,dict) or not required.issubset(job) or (set(job)-required-{"source","resolution","fps"}):
        raise ValueError("Invalid video job fields")
    export_settings(job)
    source=job.get("source")
    if source is not None and (not isinstance(source,str) or not source.strip() or len(source)>1024):
        raise ValueError("Invalid source image path")
    if not isinstance(job["output"],str) or not job["output"].strip() or len(job["output"])>1024:
        raise ValueError("Invalid output path")
    mode = job["mode"]
    if mode not in ("base", "turbo", "adapter"):
        raise ValueError()
    if type(job["frames"]) is not int or job["frames"] not in (49, 81):
        raise ValueError()
    if not isinstance(job["negative"], str) or len(job["negative"]) > 1500:
        raise ValueError()
    if type(job["seed"]) is not int or not 0 <= job["seed"] <= 2147483647:
        raise ValueError()
    if not isinstance(job["prompt"], str) or not 0 < len(job["prompt"].strip()) <= 1500:
        raise ValueError()
    items = list(MANIFEST["base"])
    if mode == "adapter":
        items.append(user_adapter())
    elif mode == "turbo":
        items.append(MANIFEST[mode])
    return items, (4, 1.0) if mode == "turbo" else (20, 5.0)



def export_settings(job):
    resolution=job.get("resolution",480)
    fps=job.get("fps",24)
    if type(resolution) is not int or resolution not in (480,720):
        raise ValueError("Unsupported export resolution")
    if type(fps) is not int or fps not in (24,30,60):
        raise ValueError("Unsupported export fps")
    return resolution,fps


def generation_size(image_size):
    if image_size is None:
        return 832,480
    w,h=image_size
    return (832,480) if w>h else (480,832) if w<h else (480,480)


def output_size(width,height,resolution):
    return (width,height) if resolution==480 else (width*3//2,height*3//2)


def frames_at_rate(source_count,fps):
    return (source_count*fps+12)//24


def rate_positions(source_count,fps):
    for out_index in range(frames_at_rate(source_count,fps)):
        index,remainder=divmod(out_index*24,fps)
        lo=min(index,source_count-1)
        hi=min(index+1,source_count-1)
        yield lo,hi,remainder if hi!=lo else 0


def encode_video(path, source_count, width, height, resolution, fps, get_rgb):
    import av
    import numpy as np
    from PIL import Image
    out_width,out_height=output_size(width,height,resolution)
    count=frames_at_rate(source_count,fps)
    cached={}
    def picture(index):
        if index not in cached:
            data=get_rgb(index)
            if data.dtype!=np.uint8 or tuple(data.shape)!=(height,width,3):
                raise ValueError("Invalid generated frame")
            if resolution==720:
                data=np.asarray(Image.fromarray(data,"RGB").resize((out_width,out_height),Image.Resampling.LANCZOS))
            cached[index]=data
        return cached[index]

    # The .partial file and subsequent atomic publish/cancellation are owned by the host.
    with av.open(path,"w",format="mp4") as out:
        stream=out.add_stream("libx264",rate=fps)
        stream.width,stream.height,stream.pix_fmt=out_width,out_height,"yuv420p"
        if resolution==720 or fps!=24:
            stream.options={"threads":"2","crf":"18","preset":"fast"}
        for lo,hi,rem in rate_positions(source_count,fps):
            a=picture(lo)
            if rem:
                b=picture(hi)
                # Weighted RGB frame blending, not optical flow or additional generated frames.
                frame=((a.astype(np.uint16)*(fps-rem)+b.astype(np.uint16)*rem+fps//2)//fps).astype(np.uint8)
            else:
                frame=a
            out.mux(stream.encode(av.VideoFrame.from_ndarray(frame,format="rgb24")))
            for index in tuple(cached):
                if index<lo or index>hi:
                    del cached[index]
        out.mux(stream.encode())

    with av.open(path) as output:
        stream=output.streams.video[0]
        if (stream.width,stream.height)!=(out_width,out_height) or stream.average_rate!=fps:
            raise ValueError("Video export dimensions or fps did not verify")
        if stream.duration is None or abs(float(stream.duration*stream.time_base)-count/fps)>0.001:
            raise ValueError("Video export duration did not verify")
        if sum(1 for _ in output.decode(video=0))!=count:
            raise ValueError("Video export frame count did not verify")


def render(job):
    items, (steps, cfg) = plan(job)
    resolution,fps=export_settings(job)
    paths = []
    for group, (_, remote, sha) in zip(("diffusion_models", "vae", "text_encoders", "loras"), items):
        path = COMFY / "models" / group / Path(remote).name
        report("verify " + path.name)
        if path.suffix != ".safetensors" or path.resolve() != path:
            raise ValueError()
        verify(path, sha)
        paths.append(path)

    report("loading")
    os.environ.update(HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1", TRANSFORMERS_OFFLINE="1",
                      DO_NOT_TRACK="1", PYTORCH_NVML_BASED_CUDA_CHECK="1")
    sys.path.insert(0, str(COMFY))
    sys.argv = ["wan", "--disable-all-custom-nodes", "--offline",
                "--disable-metadata", "--preview-method", "none"]
    import comfy.options
    comfy.options.enable_args_parsing()
    import nodes
    import comfy.utils
    import comfy.model_management
    import folder_paths
    import torch
    import numpy as np
    import av
    av.codec.Codec("libx264", "w")
    from PIL import Image
    from comfy_extras.nodes_wan import Wan22ImageToVideoLatent
    from comfy_extras.nodes_model_advanced import ModelSamplingSD3

    for group, path in zip(("diffusion_models", "vae", "text_encoders", "loras"), paths):
        if Path(folder_paths.get_full_path_or_raise(group, path.name)).resolve() != path:
            raise ValueError()
    with torch.inference_mode():
        image = None
        w,h = generation_size(None)
        if job.get("source") is not None:
            with Image.open(io.BytesIO(Path(job["source"]).read_bytes()), formats=["PNG"]) as im:
                if max(im.size) > 1024 or getattr(im, "n_frames", 1) != 1:
                    raise ValueError()
                w,h = generation_size(im.size)
                image = torch.from_numpy(np.array(im.convert("RGB"), dtype=np.float32) / 255)[None]
        clip = nodes.CLIPLoader().load_clip(paths[2].name, "wan", "default")[0]
        encode = nodes.CLIPTextEncode().encode
        positive = encode(clip, job["prompt"])[0]
        negative = positive if cfg == 1 else encode(clip, job["negative"] or "blur, distracting flicker, duplicate subjects, abrupt camera motion")[0]
        del clip
        comfy.model_management.unload_all_models()
        gc.collect()
        comfy.model_management.soft_empty_cache()
        vae = nodes.VAELoader().load_vae(paths[1].name)[0]
        count = job["frames"]
        latent = Wan22ImageToVideoLatent.execute(vae, w, h, count, 1, image)[0]
        model = nodes.UNETLoader().load_unet(paths[0].name, "default")[0]
        if len(paths) == 4:
            model = nodes.LoraLoaderModelOnly().load_lora_model_only(model, paths[3].name, 1.0)[0]
        model = ModelSamplingSD3().patch(model, 8.0)[0]
        def progress(value, total, *args, **kwargs):
            if total == steps:
                report("step " + str(value))
        comfy.utils.set_progress_bar_global_hook(progress)
        sampler = "lcm" if job["mode"] == "turbo" else "uni_pc"
        samples = nodes.KSampler().sample(model, job["seed"], steps, cfg, sampler, "simple",
                                          positive, negative, latent)[0]
        comfy.utils.set_progress_bar_global_hook(None)
        report("saving")
        del model
        comfy.model_management.unload_all_models()
        gc.collect()
        comfy.model_management.soft_empty_cache()
        frames = nodes.VAEDecode().decode(vae, samples)[0]
        if tuple(frames.shape) != (count, h, w, 3):
            raise ValueError()
        def get_rgb(index):
            return frames[index].mul(255).clamp(0,255).byte().cpu().contiguous().numpy()
        encode_video(job["output"],count,w,h,resolution,fps,get_rgb)
        report("peak " + str(torch.cuda.max_memory_allocated() // 1048576))


if __name__ == "__main__":
    sys.stdout = sys.stderr
    render(json.loads(sys.stdin.buffer.readline().decode("utf-8")))
