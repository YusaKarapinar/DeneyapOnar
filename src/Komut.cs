using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace DeneyapOnar
{
    internal sealed class Komut
    {
        private readonly Action<string> log;
        private readonly Profil profil;
        public bool YenidenBaslat { get; private set; }
        public Komut(Profil profil, Action<string> log) { this.profil = profil; this.log = log; }

        public void Calistir(string arac, string exe, string arg, bool kullanici)
        {
            log(exe + " " + arg);
            var saat = Stopwatch.StartNew();
            int? kod = null;
            try
            {
                if (kullanici) kod = Oturumda(exe, arg);
                else
                {
                    using (var surec = Process.Start(new ProcessStartInfo(exe, arg)
                    {
                        UseShellExecute = false, CreateNoWindow = true,
                        WorkingDirectory = Environment.SystemDirectory
                    }))
                    {
                        surec.WaitForExit();
                        kod = surec.ExitCode;
                    }
                }
                YenidenBaslat |= Onarim.Cikis(arac, kod.Value);
            }
            finally { log($"{arac} çıkış {kod?.ToString() ?? "alınamadı"} • {saat.ElapsedMilliseconds} ms"); }
        }

        // Kullanıcının değiştirebildiği exe ve CLI eklentilerini yönetici olarak başlatma.
        private int Oturumda(string exe, string arg)
        {
            dynamic servis = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            servis.Connect();
            dynamic kok = servis.GetFolder(@"\");
            dynamic tanim = servis.NewTask(0);
            tanim.Principal.UserId = profil.Sid;
            tanim.Principal.LogonType = 3; // TASK_LOGON_INTERACTIVE_TOKEN
            tanim.Principal.RunLevel = 0;
            tanim.Settings.DisallowStartIfOnBatteries = false;
            tanim.Settings.StopIfGoingOnBatteries = false;
            tanim.Settings.ExecutionTimeLimit = "PT0S";
            dynamic eylem = tanim.Actions.Create(0);
            eylem.Path = exe;
            eylem.Arguments = arg;
            eylem.WorkingDirectory = Path.GetDirectoryName(exe);
            string ad = "DeneyapOnar-" + Guid.NewGuid().ToString("N");
            dynamic gorev = kok.RegisterTaskDefinition(ad, tanim, 2, profil.Sid, null, 3);
            try
            {
                gorev.Run(null);
                do { Thread.Sleep(300); gorev = kok.GetTask(ad); }
                while (gorev.State == 2 || gorev.State == 4);
                return (int)gorev.LastTaskResult;
            }
            finally { kok.DeleteTask(ad, 0); }
        }
    }
}
