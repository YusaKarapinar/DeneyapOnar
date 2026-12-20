namespace KartOnar
{
    internal static class GuncellemeDugmesi
    {
        public const string Denetle = "Güncellemeleri denetle";

        public static bool Etkin(bool denetleniyor, bool islemVar, bool gonderiliyor, bool destekIslem) =>
            !denetleniyor && !islemVar && !gonderiliyor && !destekIslem;

        public static string Metin(GuncellemeKontrolSonucu sonuc)
        {
            if (sonuc == null) return "Denetlenemedi";
            return sonuc.GuncellemeVar ? "Güncelle (" + sonuc.YeniSurum.Etiket + ")" : "Güncel (" + sonuc.MevcutSurum + ")";
        }
    }
}
