namespace PortfolioSim.Domain.Enums;

/// <summary>Fiyat geçmişi kaydının çözünürlüğü. İki türün saklama süresi ve grafikte gösterimi farklıdır.</summary>
public enum FiyatKaydiTuru
{
    /// <summary>Uygulama açıkken canlı fiyattan dakikada bir alınan kayıt (7 gün saklanır, "24 saat" grafiği).</summary>
    Dakikalik,

    /// <summary>Günde bir kapanış/referans fiyatı (geçmiş doldurma; 60 iş günü saklanır, grafikte son 30 iş günü).</summary>
    Gunluk,
}
