using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace DeneyapOnar
{
    internal sealed class Komut
    {
        private readonly Action<string> log;
        private readonly Profil profil;
        private readonly CancellationToken iptal;
        public bool YenidenBaslat { get; private set; }
        public Komut(Profil profil, Action<string> log, CancellationToken iptal)
        {
            this.profil = profil;
            this.log = log;
            this.iptal = iptal;
        }

        public void Calistir(string arac, string exe, string arg, bool kullanici)
        {
            var kod = Kod(arac, exe, arg, kullanici);
            if (arac == "msiexec" && arg.StartsWith("/x ", StringComparison.Ordinal) && kod == 1605)
            {
                log("MSI zaten kaldırılmış.");
                return;
            }
            YenidenBaslat |= Onarim.Cikis(arac, kod);
        }

        public void YenidenBaslatIste() => YenidenBaslat = true;

        /// <summary>Komutu çalıştırır ve çıkış kodunu yorumlamadan döndürür.</summary>
        public int Kod(string arac, string exe, string arg, bool kullanici)
        {
            log(exe + " " + arg);
            var saat = Stopwatch.StartNew();
            int? kod = null;
            using (var sinir = CancellationTokenSource.CreateLinkedTokenSource(iptal))
                try
                {
                    sinir.CancelAfter(TimeSpan.FromMinutes(30));
                    sinir.Token.ThrowIfCancellationRequested();
                    kod = kullanici && !profil.YoneticiyeDonuldu
                        ? Oturumda(exe, arg, arac == "arduino-cli", sinir.Token)
                        : Dogrudan(exe, arg, sinir.Token, arac == "pnputil" || arac == "expand"
                            ? Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage) : null);
                    return kod.Value;
                }
                catch (OperationCanceledException) when (!iptal.IsCancellationRequested)
                { throw new TimeoutException(arac + " 30 dakika içinde tamamlanmadı."); }
                finally { log($"{arac} çıkış {kod?.ToString() ?? "alınamadı"} • {saat.ElapsedMilliseconds} ms"); }
        }

        private int Dogrudan(string exe, string arg, CancellationToken token, Encoding kodlama = null)
        {
            using (var surec = Process.Start(new ProcessStartInfo(exe, arg)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = kodlama,
                StandardErrorEncoding = kodlama
            }))
            {
                var cikti = surec.StandardOutput.ReadToEndAsync();
                var hata = surec.StandardError.ReadToEndAsync();
                while (!surec.WaitForExit(200))
                {
                    if (!token.IsCancellationRequested) continue;
                    try { surec.Kill(); } catch (InvalidOperationException) { }
                    surec.WaitForExit(5000);
                    token.ThrowIfCancellationRequested();
                }
                foreach (var akim in new[] { cikti, hata })
                {
                    if (!akim.Wait(2000)) log("Komut çıktı akışı kapanmadı.");
                    else if (akim.Result.Length > 0) log(akim.Result);
                }
                return surec.ExitCode;
            }
        }

        private static string Deger(string s) => "'" + s.Replace("'", "''") + "'";

        private int Oturumda(string exe, string arg, bool cli, CancellationToken token)
        {
            dynamic servis = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            servis.Connect();
            dynamic kok = servis.GetFolder(@"\");
            dynamic tanim = servis.NewTask(0);
            tanim.Principal.UserId = profil.Sid;
            tanim.Principal.LogonType = 3;
            tanim.Principal.RunLevel = 0;
            tanim.Settings.DisallowStartIfOnBatteries = false;
            tanim.Settings.StopIfGoingOnBatteries = false;
            tanim.Settings.ExecutionTimeLimit = "PT30M";
            dynamic eylem = tanim.Actions.Create(0);
            string ad = "DeneyapOnar-" + Guid.NewGuid().ToString("N");
            string cikti = Path.Combine(profil.Arduino15, ad);
            if (cli)
            {
                // Görev Zamanlayıcı stdout/stderr döndürmez. Yönlendirmeyi sınırlı oturum yapar.
                string betik = "$ErrorActionPreference='Stop'; $p=Start-Process -FilePath " + Deger(exe) +
                    " -ArgumentList " + Deger(arg) + " -NoNewWindow -Wait -PassThru -RedirectStandardOutput " +
                    Deger(cikti + ".out") + " -RedirectStandardError " + Deger(cikti + ".err") + "; exit $p.ExitCode";
                eylem.Path = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                eylem.Arguments = "-NoProfile -NonInteractive -EncodedCommand " +
                    Convert.ToBase64String(Encoding.Unicode.GetBytes(betik));
            }
            else { eylem.Path = exe; eylem.Arguments = arg; }
            eylem.WorkingDirectory = Path.GetDirectoryName(exe);
            dynamic gorev = kok.RegisterTaskDefinition(ad, tanim, 2, profil.Sid, null, 3);
            try
            {
                dynamic calisan = gorev.Run(null);
                while (!token.WaitHandle.WaitOne(200))
                {
                    gorev = kok.GetTask(ad);
                    int kod = gorev.LastTaskResult;
                    if (Onarim.GorevBitti((int)gorev.State, kod)) return kod;
                }
                try { gorev.Stop(0); }
                catch (Exception hata) { log(hata.Message); calisan.Stop(); }
                throw new OperationCanceledException(token);
            }
            finally
            {
                try { kok.DeleteTask(ad, 0); } catch (Exception hata) { log(hata.Message); }
                if (cli)
                    foreach (var yol in new[] { cikti + ".out", cikti + ".err" })
                        try
                        {
                            Yollar.Yazilabilir(profil, yol);
                            if (!File.Exists(yol)) continue;
                            log(File.ReadAllText(yol));
                            File.Delete(yol);
                        }
                        catch (Exception hata) { log("Çıktı okunamadı: " + hata.Message); }
            }
        }
    }
}
