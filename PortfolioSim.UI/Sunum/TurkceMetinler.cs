using DevExpress.XtraEditors.Controls;

namespace PortfolioSim.UI.Sunum;

/// <summary>
/// DevExpress'in kendi pencerelerindeki (XtraMessageBox) düğme yazıları varsayılan olarak İngilizce ("Yes/No").
/// Uygulamanın geri kalanı Türkçe olduğu için bu birkaç metni Türkçeleştiriyoruz; diğerleri varsayılan kalır.
/// Localizer, DevExpress'in yerelleştirme için sunduğu soyut sınıfın varsayılan uygulamasıdır; biz yalnızca
/// GetLocalizedString'i ezeriz (override, çok biçimlilik).
/// </summary>
public sealed class TurkceMetinler : Localizer
{
    public override string GetLocalizedString(StringId id) => id switch
    {
        StringId.XtraMessageBoxYesButtonText => "Evet",
        StringId.XtraMessageBoxNoButtonText => "Hayır",
        StringId.XtraMessageBoxOkButtonText => "Tamam",
        StringId.XtraMessageBoxCancelButtonText => "Vazgeç",
        _ => base.GetLocalizedString(id),
    };
}
