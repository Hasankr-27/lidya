using Microsoft.EntityFrameworkCore;
using PortfolioSim.Domain.Emirler;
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

    // Para/fiyat alanları decimal; hepsine aynı hassasiyeti tek yerden veriyoruz.
    protected override void ConfigureConventions(ModelConfigurationBuilder yapilandirma)
    {
        yapilandirma.Properties<decimal>().HavePrecision(18, 4);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Hesap>(h =>
        {
            h.Property(x => x.SahipAdi).IsRequired().HasMaxLength(100);
            // Pozisyonlar dışarıya salt okunur; EF yine de private listeye (_pozisyonlar alanına) doldurur.
            h.Navigation(x => x.Pozisyonlar).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        model.Entity<Varlik>(v =>
        {
            v.Property(x => x.Sembol).IsRequired().HasMaxLength(20);
            v.Property(x => x.Ad).HasMaxLength(100);
            v.Property(x => x.Tur).HasConversion<string>();   // okunabilir metin olarak sakla
            v.HasIndex(x => x.Sembol).IsUnique();
        });

        model.Entity<Pozisyon>(p =>
        {
            p.HasOne<Hesap>().WithMany(h => h.Pozisyonlar).HasForeignKey(x => x.HesapId).OnDelete(DeleteBehavior.Cascade);
            p.HasOne(x => x.Varlik).WithMany().HasForeignKey(x => x.VarlikId).OnDelete(DeleteBehavior.Restrict);
            p.HasIndex(x => new { x.HesapId, x.VarlikId }).IsUnique();   // bir hesapta bir varlık için tek pozisyon
        });

        // Kalıtım: Emir, LimitEmri, StopEmri, PiyasaEmri tek "Emirler" tablosunda tutulur (TPH),
        // EmirTuru sütunu satırın hangi sınıf olduğunu söyler.
        model.Entity<Emir>(e =>
        {
            e.HasDiscriminator<string>("EmirTuru")
                .HasValue<PiyasaEmri>("Piyasa")
                .HasValue<LimitEmri>("Limit")
                .HasValue<StopEmri>("Stop");
            e.Property(x => x.Yon).HasConversion<string>();
            e.Property(x => x.Durum).HasConversion<string>();
            e.HasOne(x => x.Hesap).WithMany().HasForeignKey(x => x.HesapId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Varlik).WithMany().HasForeignKey(x => x.VarlikId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Islem>(i =>
        {
            i.Property(x => x.Yon).HasConversion<string>();
            i.HasOne(x => x.Hesap).WithMany().HasForeignKey(x => x.HesapId).OnDelete(DeleteBehavior.Restrict);
            i.HasOne(x => x.Varlik).WithMany().HasForeignKey(x => x.VarlikId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
