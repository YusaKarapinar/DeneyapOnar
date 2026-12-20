"""Pages için pilot betiğini uygulamanın gömülü görev betikleriyle birleştir."""
import sys
from pathlib import Path


def ascii_oku(yol):
    try:
        return yol.read_text(encoding="ascii")
    except UnicodeDecodeError as hata:
        satir = hata.object[:hata.start].count(b"\n") + 1
        raise SystemExit(f"{yol.name}:{satir}: ASCII disi karakter. Pilot betikleri yalniz ASCII olmali.") from None


kok = Path(__file__).resolve().parents[1]
ascii_oku(kok / "scripts/tunel-kod.ps1")
pilot = ascii_oku(kok / "scripts/pilot-ssh-ac.ps1")
for ad, degisken in (("kapat", "kapat"), ("tunel", "tunelBetigi"), ("yerel", "yerelBetigi")):
    kaynak = ascii_oku(kok / f"src/Destek/{ad}.ps1")
    satir, = [s for s in pilot.splitlines() if s.startswith(f"${degisken} = [IO.File]::ReadAllText(")]
    if any(s.startswith("'@") for s in kaynak.splitlines()):
        raise ValueError(f"{ad} betiği tek tırnaklı metne gömülemiyor.")
    pilot = pilot.replace(satir, f"${degisken} = @'\n{kaynak}'@")
sys.stdout.buffer.write(pilot.encode("ascii"))
