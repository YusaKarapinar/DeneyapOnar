"""Pages için pilot betiğini uygulamanın gömülü görev betikleriyle birleştir."""
from pathlib import Path

kok = Path(__file__).resolve().parents[1]
pilot = (kok / "scripts/pilot-ssh-ac.ps1").read_text(encoding="utf-8")
for ad, degisken in (("kapat", "kapat"), ("tunel", "tunelBetigi")):
    kaynak = (kok / f"src/Destek/{ad}.ps1").read_text(encoding="utf-8")
    satir, = [s for s in pilot.splitlines() if s.startswith(f"${degisken} = [IO.File]::ReadAllText(")]
    if any(s.startswith("'@") for s in kaynak.splitlines()):
        raise ValueError(f"{ad} betiği tek tırnaklı metne gömülemiyor.")
    pilot = pilot.replace(satir, f"${degisken} = @'\n{kaynak}'@")
print(pilot, end="")
