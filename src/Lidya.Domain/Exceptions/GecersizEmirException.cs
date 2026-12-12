namespace Lidya.Domain.Exceptions;

/// <summary>Emir kurallara uymadığında (adet ≤ 0, sonuçlanmış emri iptal etmek vb.) fırlatılır.</summary>
public class GecersizEmirException : LidyaException
{
    public GecersizEmirException(string mesaj) : base(mesaj)
    {
    }
}
