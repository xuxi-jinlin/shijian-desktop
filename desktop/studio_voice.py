"""VoiceStudio OmniVoice local worker. Never send dialogue to the app history."""
import base64
import os
from pathlib import Path
import re
import struct
import sys

out = sys.stdout.buffer
sys.stdout = sys.stderr
root = Path(__file__).resolve().parent
os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1",
                  HF_HUB_DISABLE_TELEMETRY="1", HF_HUB_DISABLE_PROGRESS_BARS="1")
sys.path.insert(0, str(Path(os.environ.get("VOICESTUDIO_HOME", r"D:\VoiceStudio")) / "resources"))
import torch
import numpy as np
from scipy.signal import resample_poly
from omnivoice import OmniVoice
from omnivoice.utils.dtype import tts_dtype_name

def packet(data):
    out.write(struct.pack("<I",len(data)) + data)
    out.flush()

def run():
    folder = Path(os.environ["LOCALAPPDATA"]) / "OmniVoice/hf_cache/models--k2-fsa--OmniVoice/snapshots"
    candidates = [p for p in folder.iterdir() if (p/"model.safetensors").is_file()
                  and (p/"audio_tokenizer/model.safetensors").is_file()]
    model_dir = max(candidates,key=lambda p:p.stat().st_mtime)
    if not torch.cuda.is_available() or torch.cuda.mem_get_info()[0] < 2700*1024**2:
        raise RuntimeError("Insufficient free GPU memory")
    torch.set_num_threads(3)
    model = OmniVoice.from_pretrained(str(model_dir),device_map="cuda",
            dtype=getattr(torch,tts_dtype_name("cuda")), load_asr=False, local_files_only=True)
    prompt = model.create_voice_clone_prompt(ref_audio=str(root/"dialogue.wav"),
            ref_text=(root/"reference.txt").read_text(encoding="utf-8-sig").strip())
    packet(b"READY")
    for line in sys.stdin.buffer:
        rate, data = line.strip().split(b" ")
        if int(rate) not in (85,100,115) or len(data)>2048:
            raise ValueError("Invalid profile")
        text = base64.b64decode(data,validate=True).decode("utf8")
        text = re.sub(r"[^\w\s，。！？、：；,.!?%～\-]","",text).strip()[:160]
        if not text:
            raise ValueError("Empty text")
        samples = model.generate(text=text, language="zh", voice_clone_prompt=prompt,
                speed=0.96*int(rate)/100,seed=318)[0]
        if torch.is_tensor(samples):
            samples = samples.detach().cpu().float().numpy()
        x = np.asarray(samples,dtype=np.float32).reshape(-1)
        if not 0.15*model.sampling_rate < x.size < 38*model.sampling_rate or not np.isfinite(x).all():
            raise ValueError("Invalid audio")
        x = resample_poly(x,48000,model.sampling_rate)
        rms = np.sqrt(np.mean(x*x))
        if rms < 0.0002:
            raise ValueError("Silent output")
        x *= min(4.0,0.9/max(abs(x)),0.087/rms)
        pcm = (x*32767).astype("<i2").tobytes()
        for i in range(0,len(pcm),96000):
            packet(pcm[i:i+96000])
        packet(b"")

if __name__=="__main__":
    run()
