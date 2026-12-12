namespace Lidya.Domain.Exceptions;

/// <summary>
/// Kurallara aykırı bir veri işlemi istendiğinde fırlatılır
/// (örn. açık pozisyonu olan hesabı silmek, aynı sembolden ikinci varlık eklemek).
/// </summary>
public class IslemReddedildiException : LidyaException
{
    public IslemReddedildiException(string mesaj) : base(mesaj)
    {
    }
}
