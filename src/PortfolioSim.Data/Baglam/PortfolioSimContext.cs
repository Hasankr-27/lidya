using Microsoft.EntityFrameworkCore;
using PortfolioSim.Domain.Emirler;
using PortfolioSim.Domain.Enums;
using PortfolioSim.Domain.Modeller;

namespace PortfolioSim.Data.Baglam;

/// <summary>
/// Veritabanı bağlamı: Domain sınıflarının tablolara nasıl eşleneceğini burada tarif ederiz.
/// Domain sınıfları EF'den habersiz kalır (katmanlı mimari).
/// </summary>
public class PortfolioSimContext : DbContext
{
    public PortfolioSimContext(DbContextOptions<PortfolioSimContext> ayarlar) : base(ayarlar)
    {
    }

    public DbSet<Hesap> Hesaplar => Set<Hesap>();
    public DbSet<Varlik> Varliklar => Set<Varlik>();
    public DbSet<Pozisyon> Pozisyonlar => Set<Pozisyon>();
    public DbSet<Emir> Emirler => Set<Emir>();
    public DbSet<Islem> Islemler => Set<Islem>();
    public DbSet<KurKaydi> Kurlar => Set<KurKaydi>();
    public DbSet<FiyatKaydi> FiyatGecmisi => Set<FiyatKaydi>();
    public DbSet<KapaliUc> KapaliUclar => Set<KapaliUc>();

    // Tüm tablolar için ortak kurallar tek yerden:
    // para/fiyat alanları aynı hassasiyette, enum'lar okunabilir metin olarak saklanır.
    protected override void ConfigureConventions(ModelConfigurationBuilder yapilandirma)
    {
        yapilandirma.Properties<decimal>().HavePrecision(18, 4);
        yapilandirma.Properties<EmirYonu>().HaveConversion<string>();
        yapilandirma.Properties<EmirDurumu>().HaveConversion<string>();
        yapilandirma.Properties<VarlikTuru>().HaveConversion<string>();
        yapilandirma.Properties<Piyasa>().HaveConversion<string>();
        yapilandirma.Properties<ParaBirimi>().HaveConversion<string>();
        yapilandirma.Properties<FiyatKaydiTuru>().HaveConversion<string>();

        // SQLite tarihin UTC olduğunu saklamaz; okurken "bu UTC'dir" diye işaretliyoruz.
        yapilandirma.Properties<DateTime>().HaveConversion<UtcZamanDonusturucu>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Hesap>(h =>
        {
            h.Property(x => x.Ad).IsRequired().HasMaxLength(100);
            // Pozisyonlar dışarıya salt okunur; EF yine de private listeye (_pozisyonlar alanına) doldurur.
            h.Navigation(x => x.Pozisyonlar).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        model.Entity<Varlik>(v =>
        {
            v.Property(x => x.Sembol).IsRequired().HasMaxLength(20);
            v.Property(x => x.Ad).HasMaxLength(100);
            v.HasIndex(x => x.Sembol).IsUnique();
        });

        model.Entity<Pozisyon>(p =>
        {
            p.HasOne(x => x.Hesap).WithMany(h => h.Pozisyonlar).HasForeignKey(x => x.HesapId).OnDelete(DeleteBehavior.Cascade);
            p.HasOne(x => x.Varlik).WithMany().HasForeignKey(x => x.VarlikId).OnDelete(DeleteBehavior.Restrict);
            p.HasIndex(x => new { x.HesapId, x.VarlikId }).IsUnique();   // bir hesapta bir varlık için tek pozisyon
        });

        // Kalıtım: PiyasaEmri, LimitEmri, StopEmri tek "Emirler" tablosunda tutulur (TPH),
        // EmirTuru sütunu satırın hangi sınıf olduğunu söyler.
        model.Entity<Emir>(e =>
        {
            e.HasDiscriminator<string>("EmirTuru")
                .HasValue<PiyasaEmri>("Piyasa")
                .HasValue<LimitEmri>("Limit")
                .HasValue<StopEmri>("Stop");
            e.Property(x => x.IptalNedeni).HasMaxLength(Emir.IptalNedeniEnUzun);
            e.HasOne(x => x.Hesap).WithMany().HasForeignKey(x => x.HesapId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Varlik).WithMany().HasForeignKey(x => x.VarlikId).OnDelete(DeleteBehavior.Restrict);
        });

        // Günlük kur önbelleği: her para birimi için tek kayıt, her gün güncellenir.
        model.Entity<KurKaydi>(k =>
        {
            k.ToTable("Kurlar");
            k.Property(x => x.Kaynak).IsRequired().HasMaxLength(50);
            k.HasIndex(x => x.ParaBirimi).IsUnique();
        });

        // Fiyat geçmişi: grafikler için varlık başına dakikada bir fiyat. Sorgular hep "şu varlığın şu
        // zamandan sonraki kayıtları" veya "şu zamandan eski kayıtlar" olduğundan (VarlikId, Zaman) indeksli.
        model.Entity<FiyatKaydi>(f =>
        {
            f.ToTable("FiyatGecmisi");
            f.HasOne(x => x.Varlik).WithMany().HasForeignKey(x => x.VarlikId).OnDelete(DeleteBehavior.Cascade);
            f.Property(x => x.Kaynak).IsRequired().HasMaxLength(FiyatKaydi.KaynakEnUzun).HasDefaultValue(FiyatKaynaklari.Canli);
            f.Property(x => x.Tur).HasDefaultValue(FiyatKaydiTuru.Dakikalik);   // bu alanlardan önceki kayıtlar dakikalıktı
            f.HasIndex(x => new { x.VarlikId, x.Zaman });
            f.HasIndex(x => x.Zaman);
        });

        // Planda kapalı API uçları: her açılışta aynı uca boşuna istek atılmasın diye. Sağlayıcı + uç başına tek kayıt.
        model.Entity<KapaliUc>(k =>
        {
            k.ToTable("KapaliUclar");
            k.Property(x => x.Saglayici).IsRequired().HasMaxLength(KapaliUc.SaglayiciEnUzun);
            k.Property(x => x.Uc).IsRequired().HasMaxLength(KapaliUc.UcEnUzun);
            k.Property(x => x.AnahtarIzi).IsRequired().HasMaxLength(KapaliUc.AnahtarIziUzunlugu);
            k.HasIndex(x => new { x.Saglayici, x.Uc }).IsUnique();
        });

        model.Entity<Islem>(i =>
        {
            i.HasOne(x => x.Emir).WithMany().HasForeignKey(x => x.EmirId).OnDelete(DeleteBehavior.Restrict);
            i.HasOne(x => x.Hesap).WithMany().HasForeignKey(x => x.HesapId).OnDelete(DeleteBehavior.Restrict);
            i.HasOne(x => x.Varlik).WithMany().HasForeignKey(x => x.VarlikId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
