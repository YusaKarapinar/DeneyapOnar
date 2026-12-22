using System;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace KartOnar
{
    // Dosya G/Ç'si ve UI çağrıları bu kilidin dışında kalır.
    public sealed class CanliGunluk
    {
        private readonly StringBuilder metin = new StringBuilder();
        private int okunan;

        private readonly List<string> ozet = new List<string>();
        private readonly Dictionary<string, int> etkin = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> paketler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string surucu = "Sürücü";
        private bool degisti, portAtlandi;
        private readonly Dictionary<string, DateTime> baslangic = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private DateTime zaman;

        private readonly bool ogrenci;

        public CanliGunluk(Manifest manifest = null, bool ogrenci = false)
        {
            this.ogrenci = ogrenci;
            Adlandir(manifest);
        }

        /// <summary>İlk taramanın günlüğü manifest okunmadan kurulur; paket adları sonradan eklenir.</summary>
        public void Adlandir(Manifest manifest)
        {
            if (manifest == null) return;
            lock (metin)
                foreach (var p in manifest.packages)
                    paketler[GunlukKaydi.DosyaAdi(p.url)] = p.id + (p.inf == null ? "" : " sürücüsü");
        }

        public string YeniOzet()
        {
            lock (metin)
            {
                if (!degisti) return null;
                degisti = false;
                return string.Join(Environment.NewLine, ozet);
            }
        }

        private void Adim(string metin, string anahtar = null, bool bitti = false)
        {
            if (anahtar != null && etkin.TryGetValue(anahtar, out int i))
            {
                if (bitti && zaman > baslangic[anahtar] && baslangic[anahtar] != default)
                    metin += $"  ·  {(zaman - baslangic[anahtar]).TotalSeconds:0} sn";
                ozet[i] = metin;
                if (bitti) etkin.Remove(anahtar);
            }
            else
            {
                if (anahtar != null && !bitti)
                {
                    etkin[anahtar] = ozet.Count;
                    baslangic[anahtar] = zaman;
                }
                ozet.Add(metin);
            }
            degisti = true;
        }

        private sealed class Indirilen
        {
            public string Ad, Saat, Kaynak = "";
            public bool Bitti;
        }

        // Adı günlükte geçmeyen indirmeler (arduino-cli'nin kart araçları) bu satırda toplanır.
        private const string DigerDosyalar = "*";
        private readonly Dictionary<string, Indirilen> indirilenler = new Dictionary<string, Indirilen>(StringComparer.OrdinalIgnoreCase);
        private string sonIndirilen;
        private DateTime? egitmenBaslangici;
        private int egitmenSayisi;

        private static string SureEki(TimeSpan sure) =>
            sure.TotalSeconds < 1 ? "" :
            sure.TotalSeconds < 60 ? $"  ·  {sure.TotalSeconds:0} sn" : $"  ·  {(int)sure.TotalMinutes} dk";

        /// <summary>Süren indirmenin özet satırını yerinde günceller. Ham günlüğe yazmaz.</summary>
        public void Indirme(IndirmeDurumu durum, DateTime simdi)
        {
            lock (metin)
            {
                zaman = simdi;
                var anahtar = sonIndirilen ?? DigerDosyalar;
                if (!indirilenler.TryGetValue(anahtar, out var x))
                    indirilenler[anahtar] = x = new Indirilen { Ad = "Paket dosyaları", Saat = $"{simdi:HH:mm}  " };
                x.Bitti = durum.Son;
                // Anahtar etkin kalır; SHA256 satırı aynı satırı "indirildi ve doğrulandı" yapar.
                Adim(x.Saat + (durum.Son ? "✓ " + x.Ad + x.Kaynak + " indirildi" + SureEki(durum.Gecen)
                    : "⟳ " + x.Ad + x.Kaynak + " indiriliyor · " + durum.Ayrinti), anahtar);
                if (durum.Son) sonIndirilen = null;
            }
        }

        // Hata, iptal veya işlem sonunda "indiriliyor" satırı asılı kalmasın.
        private void IndirmeleriKapat()
        {
            foreach (var x in indirilenler)
            {
                if (!x.Value.Bitti && etkin.ContainsKey(x.Key))
                    Adim(x.Value.Saat + "– " + x.Value.Ad + " indirmesi sona erdi", x.Key);
                etkin.Remove(x.Key);
            }
            indirilenler.Clear();
            sonIndirilen = null;
        }

        private string PaketAdi(string dosya)
        {
            if (!paketler.TryGetValue(dosya, out string ad))
                ad = dosya.EndsWith(".cab", StringComparison.OrdinalIgnoreCase)
                    ? dosya.Substring(0, dosya.Length - 4) + " sürücüsü" : dosya;
            if (ad.EndsWith(" sürücüsü")) surucu = ad;
            return ad;
        }

        private void PortAtlandi(string saat)
        {
            portAtlandi = true;
            Adim(saat + "– COM portu atlandı: kart takılı değil", "port-atlandi");
        }

        private void Ozetle(GunlukKaydi k, ref string saat, ref bool hataYazildi)
        {
            if (k.Damgali)
            {
                zaman = k.Zaman.Value;
                saat = $"{zaman:HH:mm}  ";
            }
            var satir = k.Metin;
            switch (k.Tur)
            {
                case KayitTuru.Sure:
                case KayitTuru.KonsolTeshisi:
                    return;
                case KayitTuru.Teshis:
                    TeshisOzetle(k, saat, ref hataYazildi);
                    return;
                case KayitTuru.EgitmenBaglandi:
                    egitmenBaslangici = zaman == default ? (DateTime?)null : zaman;
                    egitmenSayisi++;
                    Adim(saat + "✓ " + (egitmenSayisi == 1 ? satir : $"Eğitmen {egitmenSayisi} kez bağlandı"), "egitmen");
                    return;
                case KayitTuru.EgitmenAyrildi:
                    var sure = egitmenBaslangici.HasValue ? SureEki(zaman - egitmenBaslangici.Value) : "";
                    if (egitmenSayisi <= 1)
                        Adim(saat + "– " + satir + sure, "egitmen");
                    else
                        Adim(saat + $"✓ Eğitmen {egitmenSayisi} kez bağlandı", "egitmen");
                    egitmenBaslangici = null;
                    return;
                case KayitTuru.DestekKodu:
                case KayitTuru.LogGonderildi:
                    Adim(saat + "✓ " + satir);
                    return;
                case KayitTuru.DestekKoduYok:
                case KayitTuru.LogKuyrukta:
                    Adim(saat + "⚠ " + satir);
                    return;
                case KayitTuru.TunelAcilamadi:
                    // Aynı kaydın devamındaki PowerShell hata ayrıntısı yeniden özetlenmesin.
                    hataYazildi = true;
                    IndirmeleriKapat();
                    Adim(saat + "⚠ Tünel açılamadı. Yerel ağdan bağlanılabilir.");
                    return;
                case KayitTuru.KartYok:
                    PortAtlandi(saat);
                    return;
                case KayitTuru.Atlandi:
                    Adim(saat + "– " + k.Konu);
                    return;
                case KayitTuru.SiniftanAlinamadi:
                    // Anahtar etkin kalır; internetten indirme aynı satırda sürer.
                    Adim(saat + "– " + PaketAdi(k.Dosya) + " sınıf sunucusundan alınamadı", k.Dosya);
                    indirilenler[k.Dosya] = new Indirilen { Ad = PaketAdi(k.Dosya), Saat = saat, Bitti = true };
                    sonIndirilen = null;
                    return;
                case KayitTuru.Indiriliyor:
                case KayitTuru.SiniftanIndiriliyor:
                    var kaynak = k.Tur == KayitTuru.SiniftanIndiriliyor ? " sınıf sunucusundan" : "";
                    var ad = PaketAdi(k.Dosya);
                    Adim(saat + "⟳ " + ad + kaynak + " indiriliyor…", k.Dosya);
                    indirilenler[k.Dosya] = new Indirilen { Ad = ad, Saat = saat, Kaynak = kaynak };
                    sonIndirilen = k.Dosya;
                    return;
                case KayitTuru.Dogrulandi:
                    Adim(saat + "✓ " + PaketAdi(k.Dosya) + (indirilenler.TryGetValue(k.Dosya, out var onceki) ? onceki.Kaynak : "") +
                        (etkin.ContainsKey(k.Dosya) ? " indirildi ve doğrulandı" : " doğrulandı"), k.Dosya, true);
                    indirilenler.Remove(k.Dosya);
                    if (string.Equals(sonIndirilen, k.Dosya, StringComparison.OrdinalIgnoreCase)) sonIndirilen = null;
                    return;
                case KayitTuru.SurucuKuruluyor:
                    surucu = k.Konu;
                    Adim(saat + "⟳ " + surucu + " hazırlanıyor…", "kurulum");
                    return;
                case KayitTuru.SurucuKuruldu:
                    Adim(saat + "✓ " + k.Konu + " sürücüsü kuruldu", "kurulum", true);
                    return;
                case KayitTuru.DestekAcildi:
                case KayitTuru.DestekKapatildi:
                    IndirmeleriKapat();
                    Adim(saat + "✓ " + satir, "destek", true);
                    return;
                case KayitTuru.DestekSuruyor:
                    Adim(saat + "⟳ " + satir, "destek");
                    return;
                case KayitTuru.PortYok:
                    Adim(saat + "⚠ Kart takılı değil. USB kablosunu kontrol edip kartı yeniden bağlayın.");
                    return;
                case KayitTuru.Uyari:
                    Adim(saat + "⚠ " + satir + " Logu kopyalayıp destek ekibiyle paylaşın.");
                    return;
                case KayitTuru.OnarimKesildi:
                    Adim(saat + "✕ " + satir, IslemAnahtari, true);
                    return;
            }

            if (k.Surucu == SurucuKomutu.Ac)
                Adim(saat + "⟳ " + surucu + " hazırlanıyor…", "kurulum");
            else if (k.Surucu == SurucuKomutu.Ekle)
                Adim(saat + "⟳ " + surucu + " Windows’a kuruluyor…", "kurulum");
            else if (k.Onem == KayitOnemi.Hata)
            {
                IndirmeleriKapat();
                if (hataYazildi) return;
                hataYazildi = true;
                var oneri = k.YenidenBaslatma ? "Bilgisayarı yeniden başlatın."
                    : satir.Contains("Arduino IDE.exe") ? "Arduino IDE’yi yükleyip yeniden deneyin."
                    : "Teknik detayı kontrol edin ve logu kopyalayıp destek ekibiyle paylaşın.";
                Adim(saat + "✕ " + (k.Konu ?? "İşlem") + " tamamlanamadı. " + oneri, IslemAnahtari, true);
            }
            else if (k.YenidenBaslatma)
                Adim(saat + "⚠ Bilgisayarı yeniden başlatın.");
        }

        private string IslemAnahtari => etkin.ContainsKey("kurulum") ? "kurulum" : "destek";

        private void TeshisOzetle(GunlukKaydi k, string saat, ref bool hataYazildi)
        {
            if (k.TeshisDurumu == Durum.Tamam)
            {
                Adim(saat + "✓ " + k.Konu + " hazır");
                return;
            }
            if (k.Onem == KayitOnemi.Normal) return;
            bool hata = k.Onem == KayitOnemi.Hata;
            if (hata && hataYazildi) return;
            hataYazildi |= hata;
            var oneri = Regex.IsMatch(k.Metin, "kart takılı değil|USB|bağlı değil", RegexOptions.IgnoreCase)
                ? "USB kablosunu kontrol edip kartı yeniden bağlayın."
                : "Kurulum teşhisinde ilgili satırı kontrol edip yeniden deneyin.";
            Adim(saat + (hata ? "✕ " : "⚠ ") + k.Konu + "  " + k.TeshisMesaji + "  " + oneri);
        }

        /// <summary>Geçmiş günlüğün özeti. Her satır ayrı özetlenir; onarım hatasının devamı yinelenmez.</summary>
        internal void OzeteEkle(IEnumerable<GunlukKaydi> kayitlar)
        {
            lock (metin)
                foreach (var k in kayitlar)
                {
                    if (k.Devam && k.Tur == KayitTuru.OnarimHatasi) continue;
                    zaman = default;
                    string saat = "";
                    bool hataYazildi = false;
                    Ozetle(k, ref saat, ref hataYazildi);
                }
        }

        public void Ekle(string satir, bool onarimHatasi = false, bool ozetle = true) =>
            Ekle(new OturumLogu(satir, onarimHatasi, ozetle));

        public void Ekle(OturumLogu kayit) => Ekle(kayit, false);
        internal void EkranaEkle(OturumLogu kayit) => Ekle(kayit, true);

        private void Ekle(OturumLogu kayit, bool kartUstCubukta)
        {
            lock (metin)
            {
                var satir = kayit.Satir;
                if (!kayit.YalnizOzet) metin.AppendLine(satir);
                // Onarım adımı teşhisle biter; iptal günlüğe ayrı satır yazmaz.
                if (kayit.Teshis != null) IndirmeleriKapat();
                if (!kayit.Ozetle) return;
                zaman = default;
                string saat = "";
                bool hataYazildi = false;
                void MetniOzetle(string metin)
                {
                    foreach (var k in GunlukKaydi.Oku(metin, kayit.OnarimHatasi))
                        Ozetle(k, ref saat, ref hataYazildi);
                }

                MetniOzetle(kayit.Giris ?? satir);
                if (kayit.Teshis == null) return;
                foreach (var s in kayit.Teshis)
                {
                    if (kartUstCubukta && s.KartBekliyor) continue;
                    if (s.KartBekliyor && (ogrenci || portAtlandi))
                    {
                        if (portAtlandi) PortAtlandi(saat);
                        else Adim(saat + "◷ Kart algılanmadı. USB bağlantısı bekleniyor.");
                    }
                    else MetniOzetle(GunlukSatiri.Teshis(s.Ad, s.Sonuc));
                }
            }
        }

        public string Sonraki(int sinir)
        {
            if (sinir < 2) throw new ArgumentOutOfRangeException(nameof(sinir));
            lock (metin)
            {
                int adet = Math.Min(sinir, metin.Length - okunan);
                if (adet == 0) return "";
                // RichTextBox'a ayrı çağrılarda yarım karakter veya CR/LF göndermeyelim.
                char son = metin[okunan + adet - 1];
                if (okunan + adet < metin.Length && (char.IsHighSurrogate(son) || son == '\r')) adet--;
                var parca = metin.ToString(okunan, adet);
                okunan += adet;
                return parca;
            }
        }

        public override string ToString()
        {
            lock (metin) return metin.ToString();
        }
    }
}
