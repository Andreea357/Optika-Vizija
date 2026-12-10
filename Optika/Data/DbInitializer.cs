using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Optika.Models;

namespace Optika.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        using var scope = services.CreateScope();
        var scoped = scope.ServiceProvider;

        var db = scoped.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();

        var roleManager = scoped.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "Admin", "Customer" })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        var userManager = scoped.GetRequiredService<UserManager<ApplicationUser>>();
        var adminEmail = configuration["Admin:Email"] ?? "admin@vizija.ba";
        var adminPassword = configuration["Admin:Password"];
        var admin = await userManager.FindByEmailAsync(adminEmail);
        if (admin is null)
        {
            if (string.IsNullOrWhiteSpace(adminPassword))
            {
                throw new InvalidOperationException(
                    "Admin nalog ne postoji. Postavi Admin__Email i Admin__Password varijable prije prvog pokretanja.");
            }

            admin = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true,
                FullName = "Administrator Vizija"
            };

            var result = await userManager.CreateAsync(admin, adminPassword);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    "Ne mogu da kreiram admin nalog: " + string.Join(", ", result.Errors.Select(e => e.Description)));
            }
        }

        if (!await userManager.IsInRoleAsync(admin, "Admin"))
        {
            await userManager.AddToRoleAsync(admin, "Admin");
        }

        // Lozinka se mijenja samo kada je eksplicitno postavljena kroz konfiguraciju.
        // Time se izbjegava hardkodirana lozinka u kodu.
        if (!string.IsNullOrWhiteSpace(adminPassword))
        {
            var resetToken = await userManager.GeneratePasswordResetTokenAsync(admin);
            var passwordResult = await userManager.ResetPasswordAsync(admin, resetToken, adminPassword);
            if (!passwordResult.Succeeded)
            {
                // Aplikacija ne smije pasti zbog neispravne Admin__Password varijable.
                // Ostaje važeća stara lozinka, a greška se jasno bilježi u logu.
                var logger = scoped.GetRequiredService<ILoggerFactory>().CreateLogger("Optika.Data.DbInitializer");
                logger.LogError(
                    "Admin lozinka nije promijenjena ({Errors}). Ispravi Admin__Password i restartuj aplikaciju.",
                    string.Join(" ", passwordResult.Errors.Select(e => e.Description)));
            }
        }

        if (await db.Categories.AnyAsync())
        {
            return;
        }

        var naocare = new Category { Name = "Naočare", Slug = "naocare", Description = "Okviri za svaki stil i lice" };
        var sunce = new Category { Name = "Sunčane naočare", Slug = "sunčane-nacare", Description = "Zaštita od sunca sa stilom" };
        var kontakt = new Category { Name = "Kontaktna sočiva", Slug = "kontaktna-sociva", Description = "Komfor tokom cijelog dana" };
        var dodaci = new Category { Name = "Dodaci", Slug = "dodaci", Description = "Krpe, rastvori i ostalo" };

        db.Categories.AddRange(naocare, sunce, kontakt, dodaci);

        db.Products.AddRange(
            new Product
            {
                Name = "Klasične crne naočare", Slug = "klasicne-crne-naocare",
                Description = "Elegantni crni okvir, lagan i udoban za nošenje tokom cijelog dana. Univerzalan izgled koji odgovara svakom stilu.",
                Price = 89m, ImageUrl = "/slike/naocare.svg", Category = naocare, Stock = 12
            },
            new Product
            {
                Name = "Metalik okvir - zlatni", Slug = "metalik-okvir-zlatni",
                Description = "Tanki metalik okvir u zlatnoj boji. Suptilan i sofisticiran dodatak svakodnevnom izgledu.",
                Price = 109m, ImageUrl = "/slike/naocare-zlato.svg", Category = naocare, Stock = 8
            },
            new Product
            {
                Name = "Sunčane naočare Explorer", Slug = "suncane-naocare-explorer",
                Description = "Zatamnjena stakla sa UV zaštitom, idealne za vožnju i ljetne šetnje.",
                Price = 79m, ImageUrl = "/slike/sunce.svg", Category = sunce, Stock = 15
            },
            new Product
            {
                Name = "Sunčane naočare Urban", Slug = "suncane-naocare-urban",
                Description = "Moderan okvir i tamna stakla za gradski stil. Lagana konstrukcija i UV400 zaštita.",
                Price = 95m, ImageUrl = "/slike/sunce.svg", Category = sunce, Stock = 10
            },
            new Product
            {
                Name = "Mjesečna kontaktna sočiva (6 kom)", Slug = "mjesecna-kontaktna-sociva",
                Description = "Meka kontaktna sočiva za mjesečno nošenje. Pakovanje od 6 komada, visok nivo komfora.",
                Price = 65m, ImageUrl = "/slike/kontakt.svg", Category = kontakt, Stock = 20
            },
            new Product
            {
                Name = "Rastvor za kontaktna sočiva 360 ml", Slug = "rastvor-za-sociva-360",
                Description = "Višenamjenski rastvor za čišćenje, ispiranje i čuvanje kontaktnih sočiva.",
                Price = 35m, ImageUrl = "/slike/dodaci.svg", Category = dodaci, Stock = 30
            },
            new Product
            {
                Name = "Mikrofiber krpa za naočare", Slug = "mikrofiber-krpa",
                Description = "Mehka krpa koja pažljivo čisti stakla bez ostavljanja tragova.",
                Price = 8m, ImageUrl = "/slike/dodaci.svg", Category = dodaci, Stock = 50
            }
        );

        await db.SaveChangesAsync();
    }
}
