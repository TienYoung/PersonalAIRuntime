"""Check the Python environment and prepare model weights."""
import argparse
from pathlib import Path

from huggingface_hub import snapshot_download

from cleanup import editor_weights
from server import MODEL, WINDOWS_MODEL_REVISION


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--offline", action="store_true")
    offline = parser.parse_args().offline
    import torch
    from imageio_ffmpeg import get_ffmpeg_exe
    if not torch.cuda.is_available():
        raise RuntimeError("PyTorch cannot access CUDA. Check the NVIDIA driver.")
    print("GPU:", torch.cuda.get_device_name(0))
    print("FFmpeg:", get_ffmpeg_exe())
    print("Preparing ASR weights...", flush=True)
    snapshot = Path(snapshot_download(MODEL, revision=WINDOWS_MODEL_REVISION,
                                      local_files_only=offline, allow_patterns=["*.json", "*.txt", "*.safetensors"]))
    for name in ("config.json", "preprocessor_config.json", "tokenizer_config.json",
                 "model.safetensors.index.json", "model-00001-of-00002.safetensors",
                 "model-00002-of-00002.safetensors", "vocab.json", "merges.txt", "chat_template.json"):
        if not (snapshot / name).is_file():
            raise FileNotFoundError(snapshot / name)
    print("Preparing editor weights...", flush=True)
    weights = Path(editor_weights(offline=offline))
    with weights.open("rb") as stream:
        if stream.read(4) != b"GGUF":
            raise ValueError(f"Invalid GGUF header: {weights}")
    print("ASR:", snapshot)
    print("Editor:", weights)


if __name__ == "__main__":
    main()
