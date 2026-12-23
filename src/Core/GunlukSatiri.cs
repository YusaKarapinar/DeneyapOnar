using System;

namespace KartOnar
{
    internal static class GunlukSatiri
    {
        public const string UyariBasi = "Uyarı";
        public static string Uyari(string mesaj) => UyariBasi + ": " + mesaj;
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
        public const string IndiriliyorBasi = "İndiriliyor ";
        public static string Indiriliyor(Uri url) => IndiriliyorBasi + url;
        public const string SiniftanIndiriliyorBasi = "Sınıf sunucusundan indiriliyor ";
        public const string SiniftanAlinamadiBasi = "Sınıf sunucusundan alınamadı ";
        public const string NedenAyraci = " • ";
        public static string SiniftanIndiriliyor(string dosya) => SiniftanIndiriliyorBasi + dosya;
        public static string SiniftanAlinamadi(string dosya, string neden) => SiniftanAlinamadiBasi + dosya + NedenAyraci + neden;
        public const string DogrulandiBasi = "SHA256 doğrulandı ";
        public static string Dogrulandi(string yol) => DogrulandiBasi + yol;
        public const string SurucuIci = " sürücüsü ";
        public const string KuruluyorSonu = SurucuIci + "kuruluyor";
        public const string KurulduSonu = " kuruldu.";
        public static string Kuruluyor(string ad) => ad + KuruluyorSonu;
        public static string Kuruldu(string ad, string surum) => ad + SurucuIci + surum + KurulduSonu;
        public static string OnarimHatasi(string ad, string hata) => ad + NedenAyraci + hata;
        /// <summary>Onarım hatasının günlükteki ön eki. Damgayla birlikte eklenir; özette ve bildirimde görünmez.</summary>
        public const string OnarimHatasiBasi = "Onarım hatası" + NedenAyraci;
        public const string LogHatasiBasi = "Log yazılamadı";
        public static string LogHatasi(string hata) => LogHatasiBasi + ": " + hata;

        /// <summary>Bilgisayar adıyla uygulama sürümünün arası. Otomatik gizleme adı buradan tanır.</summary>
        public const string UygulamaIci = " KartOnar ";
        public static string TaramaBasligi(string makine, string surum) => makine + UygulamaIci + surum;
        public const string OnarimBasi = "KartOnar ";
        public static string OnarimBasligi(string surum, string makine, string hesap, string profil) =>
            $"{OnarimBasi}{surum} {makine} {hesap} {profil}";
        public const string HedefBasi = "Hedef kullanıcı: ";
        public const string ProfilIci = " | Profil: ";
        public static string HedefKullanici(string hesap, string profil) => HedefBasi + hesap + ProfilIci + profil;
        public static string DizinHatasi(string hata) =>
            Uyari("Güvenli çalışma dizini hazırlanamadı. Log dosyasına yazılmayacak. " + hata);

        public const string DestekAciliyor = "Uzak destek açılıyor…";
        public const string DestekKapatiliyor = "Uzak destek kapatılıyor…";
        public const string DestekAcildi = "Uzak destek açıldı";
        public const string DestekKapatildi = "Uzak destek kapatıldı";
        public static string DestekBasladi(bool ac) => ac ? DestekAciliyor : DestekKapatiliyor;
        public static string DestekBitti(bool ac) => (ac ? DestekAcildi : DestekKapatildi) + ".";
        public const string DestekBasarisiz = "Uzak destek işlemi başarısız.";
        public const string TunelDeneniyor = "Tünel yeniden deneniyor…";
        public const string TunelDenendi = "Tünel denemesi tamamlandı.";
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
