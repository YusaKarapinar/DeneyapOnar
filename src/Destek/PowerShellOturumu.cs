using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace KartOnar
{
    /// <summary>
    /// Birkaç betiği aynı PowerShell sürecinde sırayla çalıştırır; süreç ve modüller bir kez yüklenir.
    /// Betikler standart girdiden tek tek gönderilir, her birinin sonucu beklenir. Çağıran, iki betik arasında
    /// kendi denetimini yapabilir. Hata, süre aşımı veya sürecin kapanması o adımın hatasıdır; betik yeniden denenmez.
    /// </summary>
    internal sealed class PowerShellOturumu : IDisposable
    {
        private const string bas = "KartOnarSonuc ";
        private readonly Process surec;
        private readonly Task<string> hataAkisi;
        private readonly Action<string> log;
        private readonly TimeSpan sinir;
        private bool hazir;

        /// <summary>Süreci başlatır, hazır olmasını beklemez.</summary>
        public PowerShellOturumu(string exe, string modul, TimeSpan sinir, Action<string> log)
        {
            this.sinir = sinir;
            this.log = log ?? (_ => { });
            surec = Process.Start(new ProcessStartInfo(exe, "-NoLogo -NoProfile -NonInteractive -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(Dongu(modul))))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.ASCII
            });
            hataAkisi = surec.StandardError.ReadToEndAsync();
        }

        // Tercihler genel kapsamdadır, çünkü modül komutları çağıranın değil genel kapsamın tercihini görür.
        // Her betik kendi alt kapsamında çalışır; değişkenleri sonrakine geçmez.
        private static string Dongu(string modul) => @"$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'
$bas = [long]([DateTime]::Now - [Diagnostics.Process]::GetCurrentProcess().StartTime).TotalMilliseconds
$saat = [Diagnostics.Stopwatch]::StartNew()
Import-Module " + modul + @" -ErrorAction SilentlyContinue
$girdi = New-Object IO.StreamReader ([Console]::OpenStandardInput())
$cikis = New-Object IO.StreamWriter ([Console]::OpenStandardOutput())
$cikis.AutoFlush = $true
function Metin($m) { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([string]$m)) }
$cikis.WriteLine('" + bas + @"' + $bas + ' ' + $saat.ElapsedMilliseconds)
while ($null -ne ($satir = $girdi.ReadLine())) {
    $kod = 0; $cikti = ''; $hata = ''
    try {
        $betik = [scriptblock]::Create([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($satir)))
        $cikti = (& $betik | Out-String).Trim()
    } catch { $kod = 1; $hata = $_.Exception.Message }
    $cikis.WriteLine('" + bas + @"' + $kod + ' ' + (Metin $cikti) + ' ' + (Metin $hata))
}";

        /// <summary>Betiği çalıştırır ve çıktısını döndürür. Betik hata verirse aynı iletiyle hata verir.</summary>
        public string Calistir(string kod)
        {
            var istek = new KomutIstegi(KomutAraci.PowerShell, "powershell.exe", "")
            {
                LogMetni = kod,
                SureSiniri = sinir,
                CiktiyiLogla = false
            };
            log(KomutPolitikasi.BaslangicLogu(istek));
            var saat = Stopwatch.StartNew();
            int? cikis = null;
            try
            {
                if (!hazir)
                {
                    var sureler = Oku(istek, saat);
                    log(GunlukSatiri.Sure("PowerShell", $"başlatma {sureler[0]} ms", $"modül {sureler[1]} ms",
                        $"bekleme {saat.ElapsedMilliseconds} ms"));
                    hazir = true;
                }
                var veri = Encoding.ASCII.GetBytes(Convert.ToBase64String(Encoding.UTF8.GetBytes(kod)) + "\n");
                surec.StandardInput.BaseStream.Write(veri, 0, veri.Length);
                surec.StandardInput.BaseStream.Flush();
                var sonuc = Oku(istek, saat);
                cikis = int.Parse(sonuc[0]);
                return KomutPolitikasi.Uygula(istek, new KomutSonucu(cikis.Value, Coz(sonuc[1]), Coz(sonuc[2])), log).Cikti;
            }
            catch (Exception) when (cikis == null)
            {
                // Sonucu bilinmeyen betik, hatadan sonra çalışmayı sürdürmesin.
                Oldur();
                throw;
            }
            finally { log(KomutPolitikasi.BitisLogu(istek, cikis, saat.ElapsedMilliseconds)); }
        }

        private static string Coz(string metin) => Encoding.UTF8.GetString(Convert.FromBase64String(metin));

        private string[] Oku(KomutIstegi istek, Stopwatch saat)
        {
            while (true)
            {
                var okuma = surec.StandardOutput.ReadLineAsync();
                var kalan = sinir - saat.Elapsed;
                if (!okuma.Wait(kalan > TimeSpan.Zero ? kalan : TimeSpan.Zero))
                    throw new TimeoutException(KomutPolitikasi.ZamanAsimiMesaji(istek));
                var satir = okuma.Result;
                if (satir == null)
                    throw new IOException(("PowerShell beklenmeden kapandı. " +
                        (hataAkisi.Wait(2000) ? hataAkisi.Result.Trim() : "")).Trim());
                // Betiğin doğrudan konsola yazdığı satırlar sonuç değildir.
                if (satir.StartsWith(bas, StringComparison.Ordinal)) return satir.Substring(bas.Length).Split(' ');
            }
        }

        private void Oldur()
        {
            try
            {
                surec.Kill();
                surec.WaitForExit(5000);
            }
            catch (Exception hata) when (hata is InvalidOperationException || hata is System.ComponentModel.Win32Exception) { }
        }

        /// <summary>Girdi kapanınca süreç kendiliğinden çıkar.</summary>
        public void Dispose()
        {
            try { surec.StandardInput.Close(); }
            catch (IOException) { }
            if (!surec.WaitForExit(2000)) Oldur();
            surec.Dispose();
        }
    }
}
