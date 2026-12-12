using Lidya.Domain.Enums;

namespace Lidya.Business.Kur;

/// <summary>Bir günün referans kurları: 1 birim yabancı paranın TL karşılığı.</summary>
public record GunlukKurlar(
    DateOnly KurTarihi,
    DateTime CekilmeZamani,
    string Kaynak,
    IReadOnlyDictionary<ParaBirimi, decimal> TlKarsiliklari);
