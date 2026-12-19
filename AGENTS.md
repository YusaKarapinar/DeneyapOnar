# DeneyapOnar

- Uygulama `net48` hedefli bir `WinExe` dosyasıdır. CLI çıktısını okumak için
  `Start-Process -Wait -RedirectStandardOutput` ile dosyaya yönlendirin.
- Arayüz Windows Forms kullanır. Harici UI paketi eklemeyin.
- CLI argümanları, çıkış kodları ve JSON için README’deki “Uzak destek ve komut satırı” bölümüne ve `tests/Sozlesme/golden/` dosyalarına, inceleme için `CODING_STANDARDS.md` dosyasına bakın.
- Mimari kararlar için `docs/TASARIM.md` dosyasına bakın.
- Derlemeden önce `python scripts/msi-hazirla.py` çalıştırın. Worktree’ler ortak önbelleği (`DENEYAP_ONBELLEK`) kullanır.
  Derleme, gömülecek OpenSSH MSI dosyasının özetini denetler.
- Tüm `.ps1` dosyalarını BOM olmadan kaydedin ve Windows PowerShell 5.1
  uyumunu koruyun. BOM, Pages üzerinden `irm ... | iex` çalıştırmayı bozar.

## Yerel kontroller

PowerShell 5.1'de önce `Install-Module PSScriptAnalyzer -Scope CurrentUser -Force` çalıştırın.
Depo kökünde aşağıdaki komutları kullanın.

- `powershell.exe -NoProfile -File scripts/ps-kapi.ps1`
- `dotnet test -c Release`
- `python -m unittest discover -s scripts`
- `dotnet format --verify-no-changes`
- `ruff check scripts`
