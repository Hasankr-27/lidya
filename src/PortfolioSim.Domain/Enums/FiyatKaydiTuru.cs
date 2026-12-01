namespace PortfolioSim.Domain.Enums;

/// <summary>Fiyat geçmişi kaydının çözünürlüğü. İki türün saklama süresi ve grafikte gösterimi farklıdır.</summary>
public enum FiyatKaydiTuru
{
    /// <summary>Uygulama açıkken canlı fiyattan dakikada bir alınan kayıt (7 gün saklanır, "24 saat" grafiği).</summary>
    Dakikalik,

    /// <summary>Günde bir kapanış/referans fiyatı (geçmiş doldurma; 30 iş günü saklanır, "30 gün" grafiği).</summary>
    Gunluk,
}
