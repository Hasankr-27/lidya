using PortfolioSim.Domain.Enums;

namespace PortfolioSim.Domain.Modeller;

/// <summary>
/// Bir para biriminin günlük referans kuru (1 birimin TL karşılığı). Gerçek kaynaktan günde bir kez
/// çekilir ve önbellek olarak saklanır; her para birimi için tek kayıt tutulur ve her gün güncellenir.
/// </summary>
public class KurKaydi
{
    public int Id { get; private set; }
    public ParaBirimi ParaBirimi { get; private set; }

    /// <summary>1 birim para biriminin TL karşılığı (örn. USD → 50,63).</summary>
    public decimal TlKarsiligi { get; private set; }

    /// <summary>Kurun ait olduğu gün (kaynağın yayın tarihi; hafta sonu son iş günüdür).</summary>
    public DateOnly KurTarihi { get; private set; }

    /// <summary>Kurun bizim tarafımızdan çekildiği an, UTC. "Bugün zaten çektik mi?" kontrolü buna bakar.</summary>
    public DateTime CekilmeZamani { get; private set; }

    /// <summary>Kurun geldiği kaynak (örn. "Frankfurter/TCMB").</summary>
    public string Kaynak { get; private set; } = string.Empty;

    // EF Core için parametresiz constructor.
    protected KurKaydi()
    {
    }

    public KurKaydi(ParaBirimi paraBirimi, decimal tlKarsiligi, DateOnly kurTarihi, DateTime cekilmeZamani, string kaynak)
    {
        ParaBirimi = paraBirimi;
        Guncelle(tlKarsiligi, kurTarihi, cekilmeZamani, kaynak);
    }

    /// <summary>Aynı para biriminin yeni günlük değeriyle kaydı günceller.</summary>
    public void Guncelle(decimal tlKarsiligi, DateOnly kurTarihi, DateTime cekilmeZamani, string kaynak)
    {
        if (tlKarsiligi <= 0)
            throw new ArgumentException("Kur sıfırdan büyük olmalı.", nameof(tlKarsiligi));

        TlKarsiligi = tlKarsiligi;
        KurTarihi = kurTarihi;
        CekilmeZamani = cekilmeZamani;
        Kaynak = kaynak;
    }
}
