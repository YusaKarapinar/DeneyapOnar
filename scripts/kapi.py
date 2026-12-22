"""Yerel kontrollerin tamamını tek komutla çalıştırır. Bağımsız adımlar aynı anda yürür."""
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

KOK = Path(__file__).resolve().parents[1]
PY = sys.executable


def calistir(ad, komut):
    basla = time.monotonic()
    try:
        s = subprocess.run(komut, cwd=KOK, check=False, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                           encoding="utf-8", errors="replace")
        kod, cikti = s.returncode, s.stdout
    except OSError as hata:
        kod, cikti = 1, str(hata)
    print(f"{'GEÇTİ' if kod == 0 else 'KALDI'}  {ad} ({time.monotonic() - basla:.0f} sn)", flush=True)
    if kod:
        print(cikti.rstrip(), flush=True)
    return kod == 0


def birlikte(adimlar):
    with ThreadPoolExecutor() as havuz:
        return all(list(havuz.map(lambda adim: calistir(*adim), adimlar)))


def main():
    for akis in (sys.stdout, sys.stderr):
        akis.reconfigure(encoding="utf-8")
    taban = subprocess.run(["git", "merge-base", "origin/main", "HEAD"], cwd=KOK,
                           capture_output=True, text=True, check=True).stdout.strip()
    tamam = birlikte([
        ("OpenSSH paketi", [PY, "scripts/msi-hazirla.py"]),
        ("Python testleri", [PY, "-m", "unittest", "discover", "-s", "scripts"]),
        ("ruff", ["ruff", "check", "scripts", "tools/log-kutusu"]),
        ("Boşluk denetimi", ["git", "diff", "--check", taban]),
    ])
    # Test ve biçim denetimi aynı derlemeyi okur; derleme bitmeden başlamaz.
    if calistir("Derleme", ["dotnet", "build", "-c", "Release"]):
        tamam &= birlikte([
            ("C# testleri", ["dotnet", "test", "-c", "Release", "--no-build"]),
            ("C# biçimi", ["dotnet", "format", "--verify-no-changes", "--no-restore"]),
        ])
    else:
        tamam = False
        print("ATLANDI  C# testleri ve biçimi (derleme başarısız)")
    print("PowerShell 5.1 sözdizimi ve PSScriptAnalyzer yalnız Windows'ta: scripts/ps-kapi.ps1")
    return 0 if tamam else 1


if __name__ == "__main__":
    raise SystemExit(main())
