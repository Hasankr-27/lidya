namespace Lidya.Business.YapayZeka;

/// <summary>
/// Soru sorulduktan sonra, cevabı gelmeden sohbet sıfırlandı (ör. simülasyon değişti). Cevap eski simülasyona ait
/// olduğu için geçmişe eklenmez ve gösterilmemelidir. İptalin bir türü olduğundan OperationCanceledException'dan türer:
/// arayüz onu sessizce yok sayar.
/// </summary>
public sealed class SohbetSifirlandiException : OperationCanceledException
{
    public SohbetSifirlandiException()
        : base("Cevap beklenirken sohbet sıfırlandı; eski simülasyonun cevabı gösterilmez.")
    {
    }
}
