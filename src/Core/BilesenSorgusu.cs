using System;
using System.Threading.Tasks;

namespace KartOnar
{
    /// <summary>
    /// Onay penceresi açılırken başlayan, yalnız okuyan OpenSSH bileşen sorgusu. Sonuç yalnız o onayın açılışında
    /// kullanılır. Vazgeçilirse sonuç da günlük satırları da atılır.
    /// </summary>
    internal sealed class BilesenSorgusu
    {
        private readonly BekletilenGunluk gunluk;
        private readonly Task<string> gorev;

        /// <param name="onceki">Vazgeçilen onayın sorgusu sürüyor olabilir. Bitmesi beklenir, iki sorgu aynı anda çalışmaz.</param>
        public BilesenSorgusu(Func<Action<string>, ISshOrtami> ortamOlustur, Action<string> log, BilesenSorgusu onceki)
        {
            gunluk = new BekletilenGunluk(log, null);
            var bekle = onceki?.gorev;
            gorev = Task.Run(() =>
            {
                if (bekle != null) Task.WaitAny(bekle);
                return ortamOlustur(gunluk.Yaz).OpenSshDurumuOku();
            });
        }

        /// <summary>Sorgunun bitmesini bekler. Hatayı burada değil <see cref="Sonuc"/> bildirir.</summary>
        public void Bekle() => Task.WaitAny(gorev);

        public string Sonuc()
        {
            Bekle();
            gunluk.Birak();
            return gorev.GetAwaiter().GetResult();
        }
    }
}
