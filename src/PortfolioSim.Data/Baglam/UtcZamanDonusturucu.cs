using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace PortfolioSim.Data.Baglam;

/// <summary>
/// Tüm zaman damgaları UTC saklanır. SQLite'tan okunan tarihin Kind'ı "Unspecified" gelir;
/// bu dönüştürücü onu UTC olarak işaretler, böylece ToLocalTime() doğru yerel saati verir.
/// </summary>
public class UtcZamanDonusturucu : ValueConverter<DateTime, DateTime>
{
    public UtcZamanDonusturucu()
        : base(
            yazilan => yazilan.Kind == DateTimeKind.Utc ? yazilan : yazilan.ToUniversalTime(),
            okunan => DateTime.SpecifyKind(okunan, DateTimeKind.Utc))
    {
    }
}
