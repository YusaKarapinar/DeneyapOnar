using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.Text.RegularExpressions;

namespace DeneyapOnar
{
    internal sealed class DestekDurumu
    {
        public string Ag;
        public bool Acik;
        public DateTime? Bitis;
        public string Metin
        {
            get
            {
                var durum = !Acik ? "kapalı" : Bitis == null ? "çalışıyor, kapanış görevi bulunamadı" :
                    Bitis <= DateTime.Now ? "kapanış bekleniyor" :
                    "açık • " + (Bitis.Value - DateTime.Now).ToString(@"hh\:mm\:ss") + " kaldı";
                return Ag + Environment.NewLine + "SSH " + durum;
            }
        }

        public static DestekDurumu Oku()
        {
            var ipler = NetworkInterface.GetAllNetworkInterfaces().Where(a => a.OperationalStatus == OperationalStatus.Up)
                .SelectMany(a => a.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                .Where(DestekPlani.Yerel).Distinct().Select(a => a.ToString()).ToArray();
            var ssid = "bilinmiyor";
            try
            {
                var cikti = new Komut().Calistir(new KomutIstegi(KomutAraci.Netsh, Komut.SistemAraci("netsh.exe"), "wlan show interfaces")
                {
                    SureSiniri = TimeSpan.FromSeconds(15),
                    CiktiyiLogla = false
                }).Cikti;
                var eslesme = Regex.Match(cikti, @"(?m)^[ \t]*SSID[ \t]*:[ \t]*(.+)$");
                if (eslesme.Success) ssid = eslesme.Groups[1].Value.Trim();
            }
            catch (Exception) { /* Konum izni veya WLAN hizmeti olmayabilir. */ }
            var durum = new DestekDurumu
            {
                Ag = Environment.MachineName + " • Wi-Fi " + ssid + Environment.NewLine +
                    "IPv4 " + (ipler.Length > 0 ? string.Join(", ", ipler) : "bilinmiyor")
            };
            using (var servis = new ServiceController("sshd"))
            {
                try { durum.Acik = servis.Status == ServiceControllerStatus.Running; }
                catch (InvalidOperationException hata) when ((hata.InnerException as System.ComponentModel.Win32Exception)?.NativeErrorCode == 1060)
                { return durum; }
            }
            if (durum.Acik)
            {
                dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
                zamanlayici.Connect();
                try { durum.Bitis = (DateTime)zamanlayici.GetFolder(@"\").GetTask("DeneyapOnar-SSH-Sure").NextRunTime; }
                catch (System.Runtime.InteropServices.COMException) { }
                catch (System.IO.FileNotFoundException) { }
            }
            return durum;
        }
    }
}
