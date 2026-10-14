"""Design an old-wizard narrator voice once, then speak every line with it.

VoiceDesign invents a voice from a description, but a fresh one per call, so lines
would not match. We design a few candidates on the reference line, then the Base
model clones the chosen one for all lines - same speaker throughout.
"""
import glob, json, os, sys
import soundfile as sf
import torch
from qwen_tts import Qwen3TTSModel

OUT = sys.argv[1]
HUB = os.path.expanduser("~/.cache/huggingface/hub")
def snap(name): return glob.glob(f"{HUB}/models--Qwen--{name}/snapshots/*")[0]

INSTRUCT = ("An elderly British man in his late seventies, a wise and kindly old wizard "
            "headmaster. Deep, warm, slightly husky voice with a soft rasp. Unhurried, "
            "measured pace with small theatrical pauses. Gentle, twinkling, playful humour, "
            "as if sharing a private joke. Received pronunciation.")

REF = ("Ah, there you are. Welcome to Wizard's Chess. Do come in, the pieces have been "
       "expecting you, and they are, I must warn you, rather opinionated.")

LINES = json.load(open(os.path.join(OUT, "lines.json"), encoding="utf-8"))

os.makedirs(os.path.join(OUT, "candidates"), exist_ok=True)
if not os.path.exists(os.path.join(OUT, "candidates", "voice_a.wav")):
  design = Qwen3TTSModel.from_pretrained(snap("Qwen3-TTS-12Hz-1.7B-VoiceDesign"),
                                       device_map="cuda:0", dtype=torch.bfloat16)
  for i in range(3):
    torch.manual_seed(100 + i)
    wavs, sr = design.generate_voice_design(text=REF, instruct=INSTRUCT, language="English")
    sf.write(os.path.join(OUT, "candidates", f"voice_{'abc'[i]}.wav"), wavs[0], sr)
    print("candidate", "abc"[i], f"{len(wavs[0]) / sr:.1f}s", flush=True)
  del design
torch.cuda.empty_cache()

pick = os.environ.get("PICK", "a")
ref_wav = os.path.join(OUT, "candidates", f"voice_{pick}.wav")
base = Qwen3TTSModel.from_pretrained(snap("Qwen3-TTS-12Hz-1.7B-Base"),
                                     device_map="cuda:0", dtype=torch.bfloat16)
prompt = base.create_voice_clone_prompt(ref_audio=ref_wav, ref_text=REF)
os.makedirs(os.path.join(OUT, "lines"), exist_ok=True)
ONLY = os.environ.get("ONLY")
for key, text in LINES.items():
    if ONLY and key not in ONLY.split(","): continue
    torch.manual_seed(7)
    wavs, sr = base.generate_voice_clone(text=text, language="English", voice_clone_prompt=prompt)
    sf.write(os.path.join(OUT, "lines", f"{key}.wav"), wavs[0], sr)
    print("line", key, f"{len(wavs[0]) / sr:.1f}s", flush=True)
