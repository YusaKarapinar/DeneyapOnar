using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KartOnar
{
    internal sealed class LogAktarimi
    {
        internal const string Bekliyor = "Log kuyruğa alındı. İnternet gelince yeniden deneyin veya Logu kopyala kullanın.";
        private readonly Oturum oturum;
        private readonly ILogAktarici aktarici;
        private readonly string kok;
        private readonly Func<SistemBilgisi> windowsOku;
        private readonly AtolyeBilgisi atolye;

        internal LogAktarimi(Oturum oturum, ILogAktarici aktarici, string kok, Func<SistemBilgisi> windowsOku,
            AtolyeBilgisi atolye = null)
        {
            this.atolye = atolye ?? AtolyeBilgisi.Bos;
            this.oturum = oturum;
            this.aktarici = aktarici;
            this.kok = kok;
            this.windowsOku = windowsOku;
        }

        internal static int BekleyenSayisi(string kok) => new LogKuyrugu(kok).Adet;

        private byte[] Hazirla(string metin)
        {
            var t = oturum.SonTeshis;

            if (oturum.LogYolu == null) throw new IOException("Güvenli log dizini hazır değil.");
            var paket = new LogPaketi
            {
                bilgisayar = Environment.MachineName,
                surum = typeof(LogAktarimi).Assembly.GetName().Version.ToString(),
                commit = oturum.UygulamaSurumu,
                windows = (t?.Sistem ?? windowsOku()).Surum,
                log = metin,
                // Ham günlüğe yazılmaz; böylece GitHub bildirimine de girmez.
                numara = atolye.Numara,
                kimlik = atolye.Kimlik,
                teshis = t.Satirlar.Select(s => new LogPaketi.Satir
                { ad = s.Ad, durum = s.Sonuc.Durum.ToString(), mesaj = s.Sonuc.Mesaj ?? "" }).ToArray()
            };
            return LogGonderimi.HazirlaJson(paket);
        }

        internal Onizleme Onizle(string metin)
        {
            var json = Hazirla(metin);
            var ekler = new LogKuyrugu(kok).Onizle(oturum.LogYolu);
            var icerik = new StringBuilder(Encoding.UTF8.GetString(json));
            foreach (var ek in ekler.Values) icerik.AppendLine().AppendLine().Append(Encoding.UTF8.GetString(ek));
            return new Onizleme(icerik.ToString(), LogGonderimi.Oku<LogPaketi>(json).log != metin,
                ekler.Count, () => Gonder(json, ekler));
        }

        internal sealed class Onizleme
        {
            internal string Icerik { get; }
            internal bool Kirpildi { get; }
            internal int EkSayisi { get; }
            internal Func<LogSonucu> Gonder { get; }

            internal string Ozet(string sunucu) =>
                "Maskelenmeden gönderilecek bilgiler\n" +
                "• Bilgisayar adı, atölye numarası ve kurulum kimliği\n" +
                "• Windows ve KartOnar sürümleri\n" +
                "• Teşhis sonuçları ve bu oturumun teknik günlüğü\n" +
                "• Günlükte yer alabilecek kullanıcı adı ve dosya yolları\n" +
                (EkSayisi > 0 ? $"• Kuyruktan {EkSayisi} ek kayıt\n" : "") +
                (Kirpildi ? "Günlüğün başı 1 MB sınırı için kırpıldı.\n" : "") +
                "\nHedef sunucu " + sunucu.TrimEnd('/') + "/log\n" +
                "Kodu veya bağlantıyı bilen herkes günlüğü 7 gün okuyabilir. Yalnızca eğitmeninle paylaş.";

            internal Onizleme(string icerik, bool kirpildi, int ekSayisi, Func<LogSonucu> gonder)
            {
                Icerik = icerik;
                Kirpildi = kirpildi;
                EkSayisi = ekSayisi;
                Gonder = gonder;
            }
        }

        internal LogSonucu Gonder(string metin) => Gonder(Hazirla(metin), null);

        private LogSonucu Gonder(byte[] json, IReadOnlyDictionary<string, byte[]> onay)
        {
            var sonuc = new LogKuyrugu(kok).Gonder(oturum.LogYolu, json, aktarici, onay);
            oturum.Kaydet(sonuc == null ? GunlukSatiri.LogKuyrukta : GunlukSatiri.LogGonderildi(sonuc.kod));
            return sonuc;
        }
    }
}
