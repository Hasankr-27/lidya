using PortfolioSim.Business.Fiyat;
using PortfolioSim.Business.Motor;
using PortfolioSim.Business.Servisler;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Tests;

/// <summary>Açılışta migration ve katalog yüklemesini, bellekteki boş bir SQLite üzerinde doğrular.</summary>
public class OturumTestleri
{
    private static EmirMotoru Motor() => new(new SimuleFiyatSaglayici(seed: 1), Ornek.Kur());

    [Fact]
    public void Acilis_MigrationUygularVeKataloguBirKezYukler()
    {
        using var vt = new BellekVeriTabani(semaOlustur: false);   // tablolar migration ile kurulacak
        int katalogSayisi = VarlikKatalogu.Olustur().Count;

        using (var oturum = new PortfoySimOturumu(vt.Ayarlar, Motor()))
            Assert.Equal(katalogSayisi, oturum.Varliklar.Listele().Count);

        // İkinci açılış: varlıklar çoğalmamalı.
        using (var oturum = new PortfoySimOturumu(vt.Ayarlar, Motor()))
        {
            Assert.Equal(katalogSayisi, oturum.Varliklar.Listele().Count);
            Assert.Equal("USD", oturum.Varliklar.SembolIleGetir("AAPL").ParaBirimi.ToString());
        }
    }

    [Fact]
    public void Acilis_KatalogdanSilinenVarligiGeriEkler_DigerleriniCogaltmaz()
    {
        using var vt = new BellekVeriTabani(semaOlustur: false);

        using (var oturum = new PortfoySimOturumu(vt.Ayarlar, Motor()))
            oturum.Varliklar.Sil("JPYTRY");

        using (var oturum = new PortfoySimOturumu(vt.Ayarlar, Motor()))
        {
            Assert.True(oturum.Varliklar.SembolVarMi("JPYTRY"));
            Assert.Equal(VarlikKatalogu.Olustur().Count, oturum.Varliklar.Listele().Count);
        }
    }
}
