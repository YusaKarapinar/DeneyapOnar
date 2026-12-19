// Küçük QR kod kodlayıcısı: yalnız bayt kipi, L ve M hata düzeltme, sürüm 1-40.
// ISO/IEC 18004 kurallarını izler. Yapı, Project Nayuki'nin MIT lisanslı
// "QR Code generator library" tasarımına dayanır:
// https://www.nayuki.io/page/qr-code-generator-library
// Kendi uygulamamızdır; dış paket kullanılmaz. Testler segno çıktısıyla karşılaştırır.
using System;
using System.Collections.Generic;

namespace DeneyapOnar
{
    public enum QrEcc { L, M }

    public sealed class QrKod
    {
        public int Surum { get; }
        public QrEcc Ecc { get; }
        public int Maske { get; }
        public int Boyut { get; }
        private readonly bool[,] koyu, islev;

        public bool this[int x, int y] => koyu[y, x];

        // Sıra: L, M. İndis sürümdür; 0 kullanılmaz.
        private static readonly int[][] BlokEcc = {
            new[] { -1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
            new[] { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
        };
        private static readonly int[][] BlokSayisi = {
            new[] { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
            new[] { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
        };

        /// <summary>Verilen sürüm ve düzeyde bayt kipine sığan en fazla bayt.</summary>
        public static int Kapasite(int surum, QrEcc ecc)
        {
            var bitler = VeriKodSozcugu(surum, ecc) * 8 - 4 - (surum <= 9 ? 8 : 16);
            return bitler / 8;
        }

        /// <summary>En küçük sürümü seçer; aynı sürüme sığıyorsa M düzeyini kullanır.</summary>
        public static QrKod Kodla(byte[] veri, int enBuyukSurum = 40)
        {
            if (veri == null) throw new ArgumentNullException(nameof(veri));
            if (enBuyukSurum < 1 || enBuyukSurum > 40) throw new ArgumentOutOfRangeException(nameof(enBuyukSurum));
            for (int surum = 1; surum <= enBuyukSurum; surum++)
                if (veri.Length <= Kapasite(surum, QrEcc.L))
                    return new QrKod(veri, veri.Length <= Kapasite(surum, QrEcc.M) ? QrEcc.M : QrEcc.L, surum, -1);
            throw new ArgumentException("Veri QR koda sığmıyor: " + veri.Length + " bayt.");
        }

        public QrKod(byte[] veri, QrEcc ecc, int surum, int maske = -1)
        {
            if (surum < 1 || surum > 40) throw new ArgumentOutOfRangeException(nameof(surum));
            if (maske < -1 || maske > 7) throw new ArgumentOutOfRangeException(nameof(maske));
            if (veri.Length > Kapasite(surum, ecc)) throw new ArgumentException("Veri bu sürüme sığmıyor.");
            Surum = surum;
            Ecc = ecc;
            Boyut = surum * 4 + 17;
            koyu = new bool[Boyut, Boyut];
            islev = new bool[Boyut, Boyut];

            IslevDesenleri();
            Yerlestir(Serpistir(Veri(veri)));
            if (maske == -1)
            {
                long enIyi = long.MaxValue;
                for (int m = 0; m < 8; m++)
                {
                    MaskeUygula(m);
                    BicimBilgisi(m);
                    var ceza = Ceza();
                    if (ceza < enIyi) { enIyi = ceza; maske = m; }
                    MaskeUygula(m);
                }
            }
            Maske = maske;
            MaskeUygula(maske);
            BicimBilgisi(maske);
        }

        private static int HamVeriModulu(int surum)
        {
            int sonuc = (16 * surum + 128) * surum + 64;
            if (surum >= 2)
            {
                int hizalama = surum / 7 + 2;
                sonuc -= (25 * hizalama - 10) * hizalama - 55;
                if (surum >= 7) sonuc -= 36;
            }
            return sonuc;
        }

        private static int VeriKodSozcugu(int surum, QrEcc ecc) =>
            HamVeriModulu(surum) / 8 - BlokEcc[(int)ecc][surum] * BlokSayisi[(int)ecc][surum];

        private void Ayarla(int x, int y, bool deger)
        {
            koyu[y, x] = deger;
            islev[y, x] = true;
        }

        private void IslevDesenleri()
        {
            for (int i = 0; i < Boyut; i++)
            {
                Ayarla(6, i, i % 2 == 0);
                Ayarla(i, 6, i % 2 == 0);
            }
            Bulucu(3, 3);
            Bulucu(Boyut - 4, 3);
            Bulucu(3, Boyut - 4);

            var konumlar = HizalamaKonumlari();
            int n = konumlar.Length;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    if (!(i == 0 && j == 0 || i == 0 && j == n - 1 || i == n - 1 && j == 0))
                        for (int dy = -2; dy <= 2; dy++)
                            for (int dx = -2; dx <= 2; dx++)
                                Ayarla(konumlar[i] + dx, konumlar[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);

            BicimBilgisi(0); // Yer ayırır; maske seçildikten sonra yeniden yazılır.
            if (Surum >= 7)
            {
                int kalan = Surum;
                for (int i = 0; i < 12; i++) kalan = (kalan << 1) ^ ((kalan >> 11) * 0x1F25);
                int bitler = Surum << 12 | kalan;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((bitler >> i) & 1) != 0;
                    int a = Boyut - 11 + i % 3, b = i / 3;
                    Ayarla(a, b, bit);
                    Ayarla(b, a, bit);
                }
            }
        }

        private void Bulucu(int x, int y)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || xx >= Boyut || yy < 0 || yy >= Boyut) continue;
                    int uzaklik = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Ayarla(xx, yy, uzaklik != 2 && uzaklik != 4);
                }
        }

        private int[] HizalamaKonumlari()
        {
            if (Surum == 1) return new int[0];
            int n = Surum / 7 + 2;
            int adim = (Surum * 8 + n * 3 + 5) / (n * 4 - 4) * 2;
            var sonuc = new int[n];
            sonuc[0] = 6;
            for (int i = n - 1, konum = Boyut - 7; i >= 1; i--, konum -= adim) sonuc[i] = konum;
            return sonuc;
        }

        private void BicimBilgisi(int maske)
        {
            int veri = (Ecc == QrEcc.L ? 1 : 0) << 3 | maske;
            int kalan = veri;
            for (int i = 0; i < 10; i++) kalan = (kalan << 1) ^ ((kalan >> 9) * 0x537);
            int bitler = (veri << 10 | kalan) ^ 0x5412;
            bool Bit(int i) => ((bitler >> i) & 1) != 0;

            for (int i = 0; i <= 5; i++) Ayarla(8, i, Bit(i));
            Ayarla(8, 7, Bit(6));
            Ayarla(8, 8, Bit(7));
            Ayarla(7, 8, Bit(8));
            for (int i = 9; i < 15; i++) Ayarla(14 - i, 8, Bit(i));
            for (int i = 0; i < 8; i++) Ayarla(Boyut - 1 - i, 8, Bit(i));
            for (int i = 8; i < 15; i++) Ayarla(8, Boyut - 15 + i, Bit(i));
            Ayarla(8, Boyut - 8, true);
        }

        private byte[] Veri(byte[] veri)
        {
            var bitler = new List<bool>();
            void Ekle(int deger, int uzunluk)
            {
                for (int i = uzunluk - 1; i >= 0; i--) bitler.Add(((deger >> i) & 1) != 0);
            }
            Ekle(4, 4);
            Ekle(veri.Length, Surum <= 9 ? 8 : 16);
            foreach (var b in veri) Ekle(b, 8);
            int kapasite = VeriKodSozcugu(Surum, Ecc) * 8;
            Ekle(0, Math.Min(4, kapasite - bitler.Count));
            Ekle(0, (8 - bitler.Count % 8) % 8);
            for (int dolgu = 0xEC; bitler.Count < kapasite; dolgu ^= 0xEC ^ 0x11) Ekle(dolgu, 8);
            var sonuc = new byte[bitler.Count / 8];
            for (int i = 0; i < bitler.Count; i++)
                if (bitler[i]) sonuc[i >> 3] |= (byte)(0x80 >> (i & 7));
            return sonuc;
        }

        private byte[] Serpistir(byte[] veri)
        {
            int blokSayisi = BlokSayisi[(int)Ecc][Surum];
            int eccUzunluk = BlokEcc[(int)Ecc][Surum];
            int ham = HamVeriModulu(Surum) / 8;
            int kisaBlok = blokSayisi - ham % blokSayisi;
            int kisaUzunluk = ham / blokSayisi;
            var bolen = RsBolen(eccUzunluk);
            var bloklar = new byte[blokSayisi][];
            for (int i = 0, k = 0; i < blokSayisi; i++)
            {
                int uzunluk = kisaUzunluk - eccUzunluk + (i < kisaBlok ? 0 : 1);
                var parca = new byte[uzunluk];
                Array.Copy(veri, k, parca, 0, uzunluk);
                k += uzunluk;
                var ecc = RsKalan(parca, bolen);
                var blok = new byte[kisaUzunluk + 1];
                Array.Copy(parca, blok, uzunluk);
                // Kısa bloklarda boş bırakılan bayt serpiştirmede atlanır.
                Array.Copy(ecc, 0, blok, kisaUzunluk + 1 - eccUzunluk, eccUzunluk);
                bloklar[i] = blok;
            }
            var sonuc = new List<byte>(ham);
            for (int i = 0; i < kisaUzunluk + 1; i++)
                for (int j = 0; j < blokSayisi; j++)
                    if (i != kisaUzunluk - eccUzunluk || j >= kisaBlok)
                        sonuc.Add(bloklar[j][i]);
            return sonuc.ToArray();
        }

        private static byte[] RsBolen(int derece)
        {
            var sonuc = new byte[derece];
            sonuc[derece - 1] = 1;
            int kok = 1;
            for (int i = 0; i < derece; i++)
            {
                for (int j = 0; j < derece; j++)
                {
                    sonuc[j] = Carp(sonuc[j], kok);
                    if (j + 1 < derece) sonuc[j] ^= sonuc[j + 1];
                }
                kok = Carp(kok, 0x02);
            }
            return sonuc;
        }

        private static byte[] RsKalan(byte[] veri, byte[] bolen)
        {
            var sonuc = new byte[bolen.Length];
            foreach (var b in veri)
            {
                int carpan = b ^ sonuc[0];
                Array.Copy(sonuc, 1, sonuc, 0, sonuc.Length - 1);
                sonuc[sonuc.Length - 1] = 0;
                for (int i = 0; i < sonuc.Length; i++) sonuc[i] ^= Carp(bolen[i], carpan);
            }
            return sonuc;
        }

        private static byte Carp(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        private void Yerlestir(byte[] veri)
        {
            int i = 0;
            for (int sag = Boyut - 1; sag >= 1; sag -= 2)
            {
                if (sag == 6) sag = 5;
                for (int dikey = 0; dikey < Boyut; dikey++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = sag - j;
                        bool yukari = ((sag + 1) & 2) == 0;
                        int y = yukari ? Boyut - 1 - dikey : dikey;
                        if (!islev[y, x] && i < veri.Length * 8)
                        {
                            koyu[y, x] = ((veri[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
            }
        }

        private void MaskeUygula(int maske)
        {
            for (int y = 0; y < Boyut; y++)
                for (int x = 0; x < Boyut; x++)
                {
                    bool ters;
                    switch (maske)
                    {
                        case 0: ters = (x + y) % 2 == 0; break;
                        case 1: ters = y % 2 == 0; break;
                        case 2: ters = x % 3 == 0; break;
                        case 3: ters = (x + y) % 3 == 0; break;
                        case 4: ters = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: ters = x * y % 2 + x * y % 3 == 0; break;
                        case 6: ters = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: ters = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (ters && !islev[y, x]) koyu[y, x] = !koyu[y, x];
                }
        }

        private long Ceza()
        {
            long sonuc = 0;
            var gecmis = new int[7];
            for (int ters = 0; ters < 2; ters++)
                for (int a = 0; a < Boyut; a++)
                {
                    bool renk = false;
                    int uzunluk = 0;
                    Array.Clear(gecmis, 0, 7);
                    for (int b = 0; b < Boyut; b++)
                    {
                        bool modul = ters == 0 ? koyu[a, b] : koyu[b, a];
                        if (modul == renk)
                        {
                            uzunluk++;
                            if (uzunluk == 5) sonuc += 3;
                            else if (uzunluk > 5) sonuc++;
                        }
                        else
                        {
                            GecmiseEkle(uzunluk, gecmis);
                            if (!renk) sonuc += BulucuBenzeri(gecmis) * 40;
                            renk = modul;
                            uzunluk = 1;
                        }
                    }
                    if (renk)
                    {
                        GecmiseEkle(uzunluk, gecmis);
                        uzunluk = 0;
                    }
                    GecmiseEkle(uzunluk + Boyut, gecmis);
                    sonuc += BulucuBenzeri(gecmis) * 40;
                }

            int koyuSayisi = 0;
            for (int y = 0; y < Boyut; y++)
                for (int x = 0; x < Boyut; x++)
                {
                    if (koyu[y, x]) koyuSayisi++;
                    if (x < Boyut - 1 && y < Boyut - 1 && koyu[y, x] == koyu[y, x + 1] &&
                        koyu[y, x] == koyu[y + 1, x] && koyu[y, x] == koyu[y + 1, x + 1]) sonuc += 3;
                }
            int toplam = Boyut * Boyut;
            int k = (Math.Abs(koyuSayisi * 20 - toplam * 10) + toplam - 1) / toplam - 1;
            return sonuc + k * 10;
        }

        private void GecmiseEkle(int uzunluk, int[] gecmis)
        {
            if (gecmis[0] == 0) uzunluk += Boyut; // Baştaki açık kenar boşluğu.
            Array.Copy(gecmis, 0, gecmis, 1, gecmis.Length - 1);
            gecmis[0] = uzunluk;
        }

        private static int BulucuBenzeri(int[] g)
        {
            int n = g[1];
            bool cekirdek = n > 0 && g[2] == n && g[3] == n * 3 && g[4] == n && g[5] == n;
            return (cekirdek && g[0] >= n * 4 && g[6] >= n ? 1 : 0) + (cekirdek && g[6] >= n * 4 && g[0] >= n ? 1 : 0);
        }
    }
}
