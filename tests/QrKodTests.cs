using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace DeneyapOnar.Tests
{
    // Beklenen matrisler iki bağımsız referansla üretildi (yalnız test verisi, bağımlılık değil):
    // - Sürüm tablosu: segno 1.6.6, sürüm, düzey ve maske sabit, veri tam kapasite.
    // - Kısa veri ve otomatik maske: Nayuki qrcodegen 1.8.0 (MIT). segno 1.6.6 bayt sınırında
    //   fazladan 8 sıfır bit ekliyor ve maske cezasını farklı yorumluyor; bu yüzden burada kullanılmadı.
    public class QrKodTests
    {
        private static string Ozet(QrKod q)
        {
            var metin = string.Join("\n", Enumerable.Range(0, q.Boyut).Select(y =>
                new string(Enumerable.Range(0, q.Boyut).Select(x => q[x, y] ? '1' : '0').ToArray())));
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(metin))).Replace("-", "").ToLowerInvariant().Substring(0, 16);
        }

        public static IEnumerable<object[]> Surumler() => new[]
        {
            new object[] { 1, QrEcc.L, 17, 3, "1fc63ab92b28f3b7" },
            new object[] { 1, QrEcc.M, 14, 4, "01d41f97391d261a" },
            new object[] { 2, QrEcc.L, 32, 6, "6c4d757ea467a891" },
            new object[] { 2, QrEcc.M, 26, 7, "09104f0c6d1a1fc2" },
            new object[] { 3, QrEcc.L, 53, 1, "ed31b1ec8ffe05cf" },
            new object[] { 3, QrEcc.M, 42, 2, "0fcf40539cfce39e" },
            new object[] { 4, QrEcc.L, 78, 4, "eb079c11d88dad17" },
            new object[] { 4, QrEcc.M, 62, 5, "901782c00aa7904f" },
            new object[] { 5, QrEcc.L, 106, 7, "92cb8e5b3ddcbffa" },
            new object[] { 5, QrEcc.M, 84, 0, "c7cde5e5297f482f" },
            new object[] { 6, QrEcc.L, 134, 2, "93bc52d1cc056b0e" },
            new object[] { 6, QrEcc.M, 106, 3, "adc3fca6688a1069" },
            new object[] { 7, QrEcc.L, 154, 5, "4e100ee4f9aa2871" },
            new object[] { 7, QrEcc.M, 122, 6, "f737ba1d69294246" },
            new object[] { 8, QrEcc.L, 192, 0, "9446382f31f89897" },
            new object[] { 8, QrEcc.M, 152, 1, "7eb4b0914cce54cf" },
            new object[] { 9, QrEcc.L, 230, 3, "0c8c7c18e5c6665b" },
            new object[] { 9, QrEcc.M, 180, 4, "32ef382eced903e6" },
            new object[] { 10, QrEcc.L, 271, 6, "01ab5bf74c7ec67f" },
            new object[] { 10, QrEcc.M, 213, 7, "900c39ee5d4056cf" },
            new object[] { 11, QrEcc.L, 321, 1, "9f135102223feb7a" },
            new object[] { 11, QrEcc.M, 251, 2, "aafc90c3a603d309" },
            new object[] { 12, QrEcc.L, 367, 4, "89b1249ae779b165" },
            new object[] { 12, QrEcc.M, 287, 5, "6ab3fc378989862c" },
            new object[] { 13, QrEcc.L, 425, 7, "d97a14a796bf3111" },
            new object[] { 13, QrEcc.M, 331, 0, "f4e71d29d2f85253" },
            new object[] { 14, QrEcc.L, 458, 2, "b9e38b751f11e343" },
            new object[] { 14, QrEcc.M, 362, 3, "4f640ee4aaca9229" },
            new object[] { 15, QrEcc.L, 520, 5, "d7e358506d30e67b" },
            new object[] { 15, QrEcc.M, 412, 6, "a7bc69cdad090f73" },
            new object[] { 16, QrEcc.L, 586, 0, "c3cae54f4b5400c8" },
            new object[] { 16, QrEcc.M, 450, 1, "bb08587ebd94b7cc" },
            new object[] { 17, QrEcc.L, 644, 3, "1e91aaaf79d6cdd0" },
            new object[] { 17, QrEcc.M, 504, 4, "dae0479ef8c2b2e9" },
            new object[] { 18, QrEcc.L, 718, 6, "aae7bcb29a362145" },
            new object[] { 18, QrEcc.M, 560, 7, "2bb687c1f1eed7db" },
            new object[] { 19, QrEcc.L, 792, 1, "1738cc031e06594a" },
            new object[] { 19, QrEcc.M, 624, 2, "625e7390331fea64" },
            new object[] { 20, QrEcc.L, 858, 4, "201382716f5afeb7" },
            new object[] { 20, QrEcc.M, 666, 5, "b4c5753420ce9a2b" },
            new object[] { 21, QrEcc.L, 929, 7, "daf072a6473aa67c" },
            new object[] { 21, QrEcc.M, 711, 0, "c5d0f4ceb2d9c0b8" },
            new object[] { 22, QrEcc.L, 1003, 2, "c9f79ee82406cc68" },
            new object[] { 22, QrEcc.M, 779, 3, "ebb5eded0308b036" },
            new object[] { 23, QrEcc.L, 1091, 5, "fef390c54b53183b" },
            new object[] { 23, QrEcc.M, 857, 6, "96e7d00a7877baa3" },
            new object[] { 24, QrEcc.L, 1171, 0, "ebec9ad6ad40a822" },
            new object[] { 24, QrEcc.M, 911, 1, "10343311ff60d1ae" },
            new object[] { 25, QrEcc.L, 1273, 3, "2f935d4d041f696b" },
            new object[] { 25, QrEcc.M, 997, 4, "1f2b801f83673c2d" },
            new object[] { 26, QrEcc.L, 1367, 6, "0aa7b71b17851dbc" },
            new object[] { 26, QrEcc.M, 1059, 7, "b4857c6b0cda0237" },
            new object[] { 27, QrEcc.L, 1465, 1, "3d685e968574c257" },
            new object[] { 27, QrEcc.M, 1125, 2, "2f34d3dd200410ca" },
            new object[] { 28, QrEcc.L, 1528, 4, "d3fdea2272a31468" },
            new object[] { 28, QrEcc.M, 1190, 5, "fb3ee33755abd8e8" },
            new object[] { 29, QrEcc.L, 1628, 7, "0a3725b77c828c0b" },
            new object[] { 29, QrEcc.M, 1264, 0, "cc252fd7d62d65c7" },
            new object[] { 30, QrEcc.L, 1732, 2, "569808fb3b58e489" },
            new object[] { 30, QrEcc.M, 1370, 3, "5c91c3c63a40ac13" },
            new object[] { 31, QrEcc.L, 1840, 5, "344f90df1735a5c8" },
            new object[] { 31, QrEcc.M, 1452, 6, "aaa34c6df38f4172" },
            new object[] { 32, QrEcc.L, 1952, 0, "41ff68212c5c62f3" },
            new object[] { 32, QrEcc.M, 1538, 1, "474ae59bc62e566c" },
            new object[] { 33, QrEcc.L, 2068, 3, "ccbdd5c774eb11a8" },
            new object[] { 33, QrEcc.M, 1628, 4, "c4cd3047511f8676" },
            new object[] { 34, QrEcc.L, 2188, 6, "ac8750acbc0089ba" },
            new object[] { 34, QrEcc.M, 1722, 7, "8ab283cb92748d14" },
            new object[] { 35, QrEcc.L, 2303, 1, "835f6ff56ae87ebb" },
            new object[] { 35, QrEcc.M, 1809, 2, "1fa40fcbc3a6e064" },
            new object[] { 36, QrEcc.L, 2431, 4, "2216d8edc6ef1a81" },
            new object[] { 36, QrEcc.M, 1911, 5, "f23316a120f7df2f" },
            new object[] { 37, QrEcc.L, 2563, 7, "e3e9137752e206a5" },
            new object[] { 37, QrEcc.M, 1989, 0, "b7075cfdb531c94a" },
            new object[] { 38, QrEcc.L, 2699, 2, "99417859dd1b2600" },
            new object[] { 38, QrEcc.M, 2099, 3, "7673a465e4213ec3" },
            new object[] { 39, QrEcc.L, 2809, 5, "789500e1132dfde0" },
            new object[] { 39, QrEcc.M, 2213, 6, "e03450232cd2a576" },
            new object[] { 40, QrEcc.L, 2953, 0, "55f33e1f17edcc91" },
            new object[] { 40, QrEcc.M, 2331, 1, "77df64838ae67a54" },
        };

        [Theory]
        [MemberData(nameof(Surumler))]
        public void HerSurumVeDuzeySegnoIleAyni(int surum, QrEcc ecc, int kapasite, int maske, string ozet)
        {
            Assert.Equal(kapasite, QrKod.Kapasite(surum, ecc));
            var veri = Enumerable.Range(0, kapasite).Select(i => (byte)((i * 7 + surum) % 256)).ToArray();
            var q = new QrKod(veri, ecc, surum, maske);
            Assert.Equal(surum * 4 + 17, q.Boyut);
            Assert.Equal(ozet, Ozet(q));
            Assert.Throws<ArgumentException>(() => new QrKod(new byte[kapasite + 1], ecc, surum, maske));
        }

        public static IEnumerable<object[]> OtomatikMaske() => new[]
        {
            new object[] { "HELLO", QrEcc.M, 1, 4, "c346c75add569873" },
            new object[] { "https://github.com/YusaKarapinar/DeneyapOnar/issues/new?title=a", QrEcc.M, 5, 2, "75e3bcb4b28b6369" },
            new object[] { new string('a', 500), QrEcc.L, 15, 2, "6b0c4ec9cb66ee63" },
            new object[] { "Sorun %C3%BC", QrEcc.L, 1, 4, "73c35dd4c9641ab3" },
            new object[] { new string('x', 1000), QrEcc.M, 26, 2, "e9dd5f05743a886f" },
            new object[] { string.Concat(Enumerable.Repeat("0123456789", 120)), QrEcc.L, 25, 2, "58550f54dcb29a61" },
        };

        [Theory]
        [MemberData(nameof(OtomatikMaske))]
        public void MaskeSecimiSegnoIleAyni(string metin, QrEcc ecc, int surum, int maske, string ozet)
        {
            var q = new QrKod(Encoding.UTF8.GetBytes(metin), ecc, surum);
            Assert.Equal(maske, q.Maske);
            Assert.Equal(ozet, Ozet(q));
        }

        [Fact]
        public void KisaMetinMatrisiBirebir()
        {
            var beklenen = new[]
            {
                "#######.##.#..#######",
                "#.....#..##.#.#.....#",
                "#.###.#..####.#.###.#",
                "#.###.#.#..#..#.###.#",
                "#.###.#.#...#.#.###.#",
                "#.....#.#.##..#.....#",
                "#######.#.#.#.#######",
                "........#####........",
                "#...#.######.#####..#",
                "...###..#.###..#.####",
                "#.##..#.#.##..###..#.",
                "###..#...#...##.#....",
                "..#.###..#..###...##.",
                "........###.###..#.##",
                "#######.##..##...#.#.",
                "#.....#....##..#...#.",
                "#.###.#.#..#..###.#.#",
                "#.###.#....##....#.##",
                "#.###.#..###..####...",
                "#.....#..#...##......",
                "#######.#...#####.#.#",
            };
            var q = QrKod.Kodla(Encoding.ASCII.GetBytes("HELLO"));
            Assert.Equal(1, q.Surum);
            Assert.Equal(QrEcc.M, q.Ecc);
            for (int y = 0; y < 21; y++)
                Assert.Equal(beklenen[y], new string(Enumerable.Range(0, 21).Select(x => q[x, y] ? '#' : '.').ToArray()));
        }

        [Fact]
        public void OtomatikSurumSiniriAsilmaz()
        {
            Assert.Equal(17, QrKod.Kapasite(1, QrEcc.L));
            Assert.Equal(2953, QrKod.Kapasite(40, QrEcc.L));
            var q = QrKod.Kodla(new byte[QrKod.Kapasite(30, QrEcc.L)], 30);
            Assert.Equal(30, q.Surum);
            Assert.Equal(QrEcc.L, q.Ecc);
            Assert.Throws<ArgumentException>(() => QrKod.Kodla(new byte[QrKod.Kapasite(30, QrEcc.L) + 1], 30));
            var m = QrKod.Kodla(new byte[14]);
            Assert.Equal((1, QrEcc.M), (m.Surum, m.Ecc));
            var l = QrKod.Kodla(new byte[17]);
            Assert.Equal((1, QrEcc.L), (l.Surum, l.Ecc));
        }
    }
}
