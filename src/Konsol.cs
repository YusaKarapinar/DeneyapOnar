using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KartOnar
{
    internal static partial class Konsol
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(uint pid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int tur);

        public static int Calistir(string[] args)
        {
            var handle = GetStdHandle(-11);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1)) AttachConsole(uint.MaxValue);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            var secim = Secenekler.Oku(args);
            if (secim?.Islem == "--surum")
            {
                Console.WriteLine(new WindowsGuncellemeOrtami().MevcutSurum);
                return 0;
            }
            var oturum = new Oturum(new WindowsOturumOrtami(), logHatasi: Console.Error.WriteLine);
            void Yaz(string satir) { Console.WriteLine(satir); oturum.Kaydet(satir); }

            try
            {
                if (secim == null) return KullanimYaz(Console.WriteLine);
                if (secim.Islem == "--guncelle")
                {
                    var ortam = new WindowsGuncellemeOrtami();
                    var sonuc = Guncelleme.KontrolEt(ortam, secim.OnSurum, CancellationToken.None);
                    if (!sonuc.GuncellemeVar) Console.WriteLine("Güncel: " + sonuc.MevcutSurum);
                    else if (secim.Kontrol) Console.WriteLine("Yeni sürüm var: " + sonuc.YeniSurum.Surum);
                    else
                    {
                        oturum.CalismaDiziniHazirla(secim.Yazan);
                        var surum = Guncelleme.Uygula(ortam, sonuc.YeniSurum, false, s => oturum.Kaydet(s),
                            null, CancellationToken.None);
                        Yaz($"Güncellendi: {sonuc.MevcutSurum} → {surum}");
                    }
                    return 0;
                }
                oturum.CalismaDiziniHazirla(secim.Yazan, yeniLogDosyasi: true, uyari: Console.Error.WriteLine);
                oturum.Kaydet($"{Environment.MachineName} " + string.Join(" ", args));
                if (secim.Islem == "--uzak-destek")
                {
                    var destek = new UzakDestek(new WindowsSshOrtami(Yaz), Yaz);
                    if (secim.Hedef == "ac") destek.Ac(secim.Protokol);
                    if (secim.Hedef == "kapat")
                    {
                        Yaz("Uyarı: SSH kapatılıyor. Mevcut SSH bağlantınız kesilecek.");
                        destek.Kapat();
                    }
                    var durum = destek.DurumOku();
                    var simdi = DateTime.Now;
                    Yaz(durum.Metin(simdi));
                    return durum.CikisKodu(secim.Hedef, destek.YenidenBaslat, simdi);
                }

                var teshis = oturum.Tara();
                if (secim.Islem == "--logu-gonder")
                {
                    var sonuc = WindowsOturumOrtami.LogAktarimiOlustur(oturum).Gonder(oturum.LogMetni);
                    if (sonuc == null) { Console.WriteLine(LogAktarimi.Bekliyor); return 1; }
                    Console.WriteLine(sonuc.kod + " " + sonuc.url);
                    return 0;
                }
                if (secim.Islem == "--bildir")
                {
                    // Link yalnız yazdırılır; SSH oturumunda tarayıcı açmak anlamsızdır.
                    // Hazırlık başarısızsa (LogYolu null) log dizinine güvenilmez; yalnız oturum belleği kullanılır.
                    var bilgi = Bildir.Topla(teshis, oturum.LogMetni, oturum.LogYolu);
                    Console.WriteLine(SorunBildirimi.Url(bilgi));
                    oturum.Kaydet("Sorun bildirimi linki üretildi.");
                    return 0;
                }
                return TeshisSonucunuYaz(secim, oturum, Console.WriteLine);
            }
            catch (Exception hata)
            {
                return HataYaz(secim, hata, Yaz);
            }
        }
    }
}
