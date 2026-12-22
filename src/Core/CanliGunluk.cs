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
                    paketler[Dosya(p.url)] = p.id + (p.inf == null ? "" : " sürücüsü");
        }

        private static string Dosya(string yol)
        {
            yol = yol.Split('?', '#')[0].Trim('"');
            return yol.Substring(Math.Max(yol.LastIndexOf('/'), yol.LastIndexOf('\\')) + 1);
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

        private void Ozetle(string satir, ref string saat, bool onarimHatasi, ref bool hataYazildi)
        {
            if (satir.Length >= 20 && satir[10] == 'T' && satir[19] == ' ' &&
                DateTime.TryParseExact(satir.Substring(0, 19), "s", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out zaman))
            {
                saat = satir.Substring(11, 5) + "  ";
                satir = satir.Substring(20);
            }
            if (satir.StartsWith(GunlukSatiri.SureBasi, StringComparison.Ordinal)) return;
            var sonuc = satir.Split(new[] { " | " }, 3, StringSplitOptions.None);
            if (sonuc.Length == 3 && sonuc[1] == "Tamam")
                Adim(saat + "✓ " + sonuc[0] + " hazır");
            else if (sonuc.Length == 3 && (sonuc[1] == "Uyari" || sonuc[1] == "Hata"))
            {
                bool hata = sonuc[1] == "Hata";
                if (hata && hataYazildi) return;
                hataYazildi |= hata;
                var oneri = Regex.IsMatch(satir, "kart takılı değil|USB|bağlı değil", RegexOptions.IgnoreCase)
                    ? "USB kablosunu kontrol edip kartı yeniden bağlayın."
                    : "Kurulum teşhisinde ilgili satırı kontrol edip yeniden deneyin.";
                Adim(saat + (hata ? "✕ " : "⚠ ") + sonuc[0] + "  " + sonuc[2] + "  " + oneri);
            }
            else if (satir == GunlukSatiri.EgitmenBaglandi)
            {
                egitmenBaslangici = zaman == default ? (DateTime?)null : zaman;
                egitmenSayisi++;
                Adim(saat + "✓ " + (egitmenSayisi == 1 ? satir : $"Eğitmen {egitmenSayisi} kez bağlandı"), "egitmen");
            }
            else if (satir == GunlukSatiri.EgitmenAyrildi)
            {
                var sure = egitmenBaslangici.HasValue ? SureEki(zaman - egitmenBaslangici.Value) : "";
                if (egitmenSayisi <= 1)
                    Adim(saat + "– " + satir + sure, "egitmen");
                else
                    Adim(saat + $"✓ Eğitmen {egitmenSayisi} kez bağlandı", "egitmen");
                egitmenBaslangici = null;
            }
            else if (satir.StartsWith(GunlukSatiri.DestekKodu("")) || satir.StartsWith(GunlukSatiri.LogGonderildi("")))
                Adim(saat + "✓ " + satir);
            else if (satir.StartsWith(GunlukSatiri.DestekKoduYokBasi) || satir == GunlukSatiri.LogKuyrukta)
                Adim(saat + "⚠ " + satir);
            else if (satir.StartsWith(GunlukSatiri.TunelAcilamadi))
            {
                // Aynı kaydın devamındaki PowerShell hata ayrıntısı yeniden özetlenmesin.
                hataYazildi = true;
                IndirmeleriKapat();
                Adim(saat + "⚠ Tünel açılamadı. Yerel ağdan bağlanılabilir.");
            }
            else if (satir == GunlukSatiri.Bilgi(PortKontrol.KartYok))
                PortAtlandi(saat);
            else if (satir.StartsWith("Bilgi: ") && satir.IndexOf("atlandı", StringComparison.OrdinalIgnoreCase) >= 0)
                Adim(saat + "– " + satir.Substring("Bilgi: ".Length));
            else if (satir.StartsWith(GunlukSatiri.SiniftanAlinamadiBasi))
            {
                string dosya = satir.Substring(GunlukSatiri.SiniftanAlinamadiBasi.Length)
                    .Split(new[] { GunlukSatiri.NedenAyraci }, 2, StringSplitOptions.None)[0];
                // Anahtar etkin kalır; internetten indirme aynı satırda sürer.
                Adim(saat + "– " + PaketAdi(dosya) + " sınıf sunucusundan alınamadı", dosya);
                indirilenler[dosya] = new Indirilen { Ad = PaketAdi(dosya), Saat = saat, Bitti = true };
                sonIndirilen = null;
            }
            else if (satir.StartsWith("İndiriliyor ") || satir.StartsWith("SHA256 doğrulandı ") ||
                satir.StartsWith(GunlukSatiri.SiniftanIndiriliyorBasi))
            {
                bool siniftan = satir.StartsWith(GunlukSatiri.SiniftanIndiriliyorBasi);
                bool indir = siniftan || satir.StartsWith("İndiriliyor ");
                string dosya = Dosya(satir.Substring((siniftan ? GunlukSatiri.SiniftanIndiriliyorBasi
                    : indir ? "İndiriliyor " : "SHA256 doğrulandı ").Length));
                string ad = PaketAdi(dosya);
                string kaynak = siniftan ? " sınıf sunucusundan"
                    : !indir && indirilenler.TryGetValue(dosya, out var onceki) ? onceki.Kaynak : "";
                string durum = kaynak + (indir ? " indiriliyor…" : etkin.ContainsKey(dosya) ? " indirildi ve doğrulandı" : " doğrulandı");
                Adim(saat + (indir ? "⟳ " : "✓ ") + ad + durum, dosya, !indir);
                if (indir)
                {
                    indirilenler[dosya] = new Indirilen { Ad = ad, Saat = saat, Kaynak = kaynak };
                    sonIndirilen = dosya;
                }
                else
                {
                    indirilenler.Remove(dosya);
                    if (string.Equals(sonIndirilen, dosya, StringComparison.OrdinalIgnoreCase)) sonIndirilen = null;
                }
            }
            else if (satir.EndsWith(" sürücüsü kuruluyor") || Regex.IsMatch(satir, @"(^|[\\/])expand(\.exe)? ", RegexOptions.IgnoreCase))
            {
                if (satir.EndsWith(" sürücüsü kuruluyor")) surucu = satir.Substring(0, satir.LastIndexOf(' '));
                Adim(saat + "⟳ " + surucu + " hazırlanıyor…", "kurulum");
            }
            else if (Regex.IsMatch(satir, @"(^|[\\/])pnputil(\.exe)? /add-driver", RegexOptions.IgnoreCase))
                Adim(saat + "⟳ " + surucu + " Windows’a kuruluyor…", "kurulum");
            else if (satir.Contains(" sürücüsü ") && satir.EndsWith(" kuruldu."))
                Adim(saat + "✓ " + satir.Split(' ')[0] + " sürücüsü kuruldu", "kurulum", true);
            else if (satir.StartsWith("Uzak destek açıldı") || satir.StartsWith("Uzak destek kapatıldı"))
            {
                IndirmeleriKapat();
                Adim(saat + "✓ " + satir, "destek", true);
            }
            else if (satir.StartsWith("Uzak destek açılıyor") || satir.StartsWith("Uzak destek kapatılıyor"))
                Adim(saat + "⟳ " + satir, "destek");
            else if (satir == "Ports=[]")
                Adim(saat + "⚠ Kart takılı değil. USB kablosunu kontrol edip kartı yeniden bağlayın.");
            else if (satir.StartsWith("Uyarı") || satir.StartsWith("Log yazılamadı") || satir == "Onarım durduruldu.")
                Adim(saat + "⚠ " + satir + " Logu kopyalayıp destek ekibiyle paylaşın.");
            else if (satir == Oturum.ProfilDegisti || satir == Oturum.ManifestOkunamadi)
                Adim(saat + "✕ " + satir, etkin.ContainsKey("kurulum") ? "kurulum" : "destek", true);
            else if (satir.StartsWith("Hata") || satir.Contains("başarısız") || satir.Contains("tamamlanamadı") ||
                satir.Contains("Exception:") || satir == UzakDestek.BekleyenKurulum || onarimHatasi)
            {
                IndirmeleriKapat();
                if (hataYazildi) return;
                hataYazildi = true;
                var oneri = YenidenBaslatma(satir) ? "Bilgisayarı yeniden başlatın."
                    : satir.Contains("Arduino IDE.exe") ? "Arduino IDE’yi yükleyip yeniden deneyin."
                    : "Teknik detayı kontrol edin ve logu kopyalayıp destek ekibiyle paylaşın.";
                string konu = satir.Contains(" • ") ? satir.Split('•')[0].Trim() : "İşlem";
                Adim(saat + "✕ " + konu + " tamamlanamadı. " + oneri,
                    etkin.ContainsKey("kurulum") ? "kurulum" : "destek", true);
            }
            else if (YenidenBaslatma(satir))
                Adim(saat + "⚠ Bilgisayarı yeniden başlatın.");
        }

        private static bool YenidenBaslatma(string satir) =>
            Regex.IsMatch(satir, @"(Windows|bilgisayar).*yeniden başlat|yeniden başlatın", RegexOptions.IgnoreCase);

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
                    foreach (var parca in (metin ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        Ozetle(parca, ref saat, kayit.OnarimHatasi, ref hataYazildi);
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
