using System;

namespace KartOnar
{
    internal static class GunlukSatiri
    {
        public static string Uyari(string mesaj) => "Uyarı: " + mesaj;
        public static string Bilgi(string neden) => "Bilgi: " + neden;
        public const string Durduruldu = "Onarım durduruldu.";
        public const string YenidenBaslat = "Bilgisayarı yeniden başlatın.";
        public const string WindowsBaslat = "Windows yeniden başlatılmalı.";

        /// <summary>Yalnız ölçüm satırları. Özet ve hata ayıklaması bunları yok sayar.</summary>
        public const string SureBasi = "Süre • ";
        public static string Sure(string konu, params string[] parcalar) => SureBasi + konu + " • " + string.Join(", ", parcalar);
        public static string Saniye(TimeSpan sure) =>
            sure.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR")) + " sn";
        public static string IndirmeSaatleri(string kaynak, DateTime basla, DateTime bit) =>
            Sure("Tünel programı", kaynak, basla.ToString("HH:mm:ss") + " – " + bit.ToString("HH:mm:ss"), Saniye(bit - basla));

        public static string Teshis(string ad, Sonuc sonuc) => $"{ad} | {sonuc.Durum} | {sonuc.Mesaj}";
        public static string Indiriliyor(Uri url) => "İndiriliyor " + url;
        public const string SiniftanIndiriliyorBasi = "Sınıf sunucusundan indiriliyor ";
        public const string SiniftanAlinamadiBasi = "Sınıf sunucusundan alınamadı ";
        public const string NedenAyraci = " • ";
        public static string SiniftanIndiriliyor(string dosya) => SiniftanIndiriliyorBasi + dosya;
        public static string SiniftanAlinamadi(string dosya, string neden) => SiniftanAlinamadiBasi + dosya + NedenAyraci + neden;
        public static string Dogrulandi(string yol) => "SHA256 doğrulandı " + yol;
        public static string Kuruluyor(string ad) => ad + " sürücüsü kuruluyor";
        public static string Kuruldu(string ad, string surum) => ad + " sürücüsü " + surum + " kuruldu.";
        public static string OnarimHatasi(string ad, string hata) => ad + " • " + hata;
        public static string LogHatasi(string hata) => "Log yazılamadı: " + hata;
        public static string DizinHatasi(string hata) =>
            "Uyarı: Güvenli çalışma dizini hazırlanamadı. Log dosyasına yazılmayacak. " + hata;

        public static string DestekBasladi(bool ac) => ac ? "Uzak destek açılıyor…" : "Uzak destek kapatılıyor…";
        public static string DestekBitti(bool ac) => ac ? "Uzak destek açıldı." : "Uzak destek kapatıldı.";
        public static string DestekHatasi(string ad, long ms, string hata) => $"{ad} başarısız • {ms} ms • {hata}";
        public static string KapatmaHatasi(string hata) => "Acil kapatma başarısız: " + hata;
        public const string TunelSureleriBasi = "Tunel sureleri: ";
        /// <param name="gunluk">cloudflared günlüğünün ilk görüldüğü an; dosya oluşmadıysa null.</param>
        /// <param name="adres">Tünel adresinin alındığı an; alınamadıysa null.</param>
        public static string TunelSureleri(TimeSpan kayit, TimeSpan baslatma, TimeSpan? gunluk, TimeSpan? adres)
        {
            string Sure(TimeSpan? sure) => sure == null ? "yok" : sure.Value.TotalSeconds.ToString("0.0") + " sn";
            return TunelSureleriBasi + "kayit " + Sure(kayit) + ", baslatma " + Sure(baslatma) +
                ", gunluk " + Sure(gunluk) + ", adres " + Sure(adres);
        }
        public const string TunelAcilamadi = "Yerel ağ SSH açık · Tünel açılamadı.";
        public const string EgitmenBaglandi = "Eğitmen bağlandı";
        public const string EgitmenAyrildi = "Eğitmen ayrıldı";
        public const string LogKuyrukta = "Log gönderilemedi, kuyruğa alındı.";
        public static string LogGonderildi(string kod) => "Log gönderildi: " + kod;
        public static string DestekKodu(string kod) => "Destek kodu alındı: " + kod;
        public static string DestekKoduYok(string neden) => DestekKoduYokBasi + ", tünel adresi kullanılabilir (" + neden + ").";
        public const string DestekKoduYokBasi = "Destek kodu alınamadı";
    }
}
