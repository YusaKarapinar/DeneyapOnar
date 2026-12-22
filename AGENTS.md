# KartOnar

- Uygulama `net48` hedefli bir `WinExe` dosyasıdır. CLI çıktısını okumak için
  `Start-Process -Wait -RedirectStandardOutput` ile dosyaya yönlendirin.
- Arayüz Windows Forms kullanır. Harici UI paketi eklemeyin.
- CLI argümanları, çıkış kodları ve JSON için README’deki “Uzak destek ve komut satırı” bölümüne ve `tests/Sozlesme/golden/` dosyalarına, inceleme için `CODING_STANDARDS.md` dosyasına bakın.
- Mimari kararlar için `docs/TASARIM.md` dosyasına bakın.
- Derlemeden önce `python scripts/msi-hazirla.py` çalıştırın. Worktree’ler ortak önbelleği (`DENEYAP_ONBELLEK`) kullanır.
  Derleme, gömülecek OpenSSH MSI dosyasının özetini denetler.
- Tüm `.ps1` dosyalarını BOM olmadan kaydedin ve Windows PowerShell 5.1
  uyumunu koruyun. BOM, Pages üzerinden `irm ... | iex` çalıştırmayı bozar.
- Windows’ta arayüzü doğrularken `python scripts/uzak-goruntu.py <ssh-hedefi>` ile gerçek masaüstü görüntüsünü alın.
- Gönderilen günlükleri incelemek için `tools/log-kutusu/indir.py` kullanın.
- Kurulum ve taşınabilir paket için `scripts/windows-paketle.py` ile `kurulum/KartOnar.nsi` dosyalarına bakın.

## Yerel kontroller

Depo kökünde `python scripts/kapi.py` çalıştırın. Bütün yerel kontrolleri kapsar, geçmeyen adımın çıktısını gösterir.

`.ps1` değiştiyse Windows PowerShell 5.1’de ayrıca şunları çalıştırın:

- `Install-Module PSScriptAnalyzer -Scope CurrentUser -Force` (bir kez)
- `powershell.exe -NoProfile -File scripts/ps-kapi.ps1`
