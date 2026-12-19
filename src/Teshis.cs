using System;
using System.Collections.Generic;
using System.Text;

namespace DeneyapOnar
{
    internal static class Teshis
    {
        internal static List<(string Ad, Sonuc Sonuc, IKontrol Kontrol)> Tara(StringBuilder log, out Profil profil, out Manifest manifest)
        {
            var sonuc = new List<(string, Sonuc, IKontrol)>();
            profil = null;
            manifest = null;
            try
            {
                log.AppendLine($"{DateTime.Now:s} {Environment.MachineName} DeneyapOnar {System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Teshis).Assembly.Location).ProductVersion}");
                profil = WindowsProfil.Bul(mesaj => log.AppendLine(mesaj));
                log.AppendLine($"Hedef kullanıcı: {profil.Ad} | Profil: {profil.Kok}");
                if (profil.YoneticiyeDonuldu)
                    sonuc.Add(("Profil", new Sonuc(Durum.Uyari,
                        $"Konsol kullanıcısı belirlenemedi. Yönetici profili kullanılıyor: {profil.Ad} • {profil.Kok}"), null));
                var m = manifest = Manifest.Oku();
                var sistem = new WindowsSistem(m, profil);
                var kontroller = new IKontrol[] {
                    new SurucuKontrol(sistem, m.Bul("CP210x")), new SurucuKontrol(sistem, m.Bul("CH340")),
                    new PortKontrol(sistem, m), new IdeKontrol(sistem, m.Bul("arduino-ide").version),
                    new PaketKontrol(sistem, m.Bul("deneyap:esp32")), new PaketKontrol(sistem, m.Bul("arduino:avr"))
                };
                foreach (var kontrol in kontroller)
                {
                    try { sonuc.Add((kontrol.Ad, kontrol.Calistir(), kontrol)); }
                    catch (Exception hata) { sonuc.Add((kontrol.Ad, new Sonuc(Durum.Uyari, "Okunamadı: " + hata.Message), kontrol)); }
                }
            }
            catch (Exception hata)
            {
                sonuc.Add(("Teşhis", new Sonuc(Durum.Hata, "Teşhis tamamlanamadı: " + hata.Message), null));
            }
            return sonuc;
        }
    }
}
