using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Optika.Components;
using Optika.Data;
using Optika.Models;
using Optika.Services;

var builder = WebApplication.CreateBuilder(args);

// Lokalno ostaje SQLite. U produkciji se koristi baza van kontejnera:
// SQL Server preko ConnectionStrings__SqlServer ili PostgreSQL preko DATABASE_URL.
var sqliteConnection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=vizija.db";
var sqlServerConnection = builder.Configuration.GetConnectionString("SqlServer")
    ?? builder.Configuration["SqlServer:ConnectionString"];
var postgresConnection = builder.Configuration["DATABASE_URL"]
    ?? builder.Configuration.GetConnectionString("Postgres");
var configuredProvider = builder.Configuration["Database:Provider"];

var providerKey = !string.IsNullOrWhiteSpace(configuredProvider)
    ? configuredProvider.ToLowerInvariant()
    : !string.IsNullOrWhiteSpace(sqlServerConnection) ? "sqlserver"
    : !string.IsNullOrWhiteSpace(postgresConnection) ? "postgres"
    : "sqlite";

if (providerKey is "sqlserver" && string.IsNullOrWhiteSpace(sqlServerConnection))
{
    throw new InvalidOperationException("Database:Provider=SqlServer, ali ConnectionStrings__SqlServer nije postavljen.");
}

if (providerKey is "postgres" or "postgresql" && string.IsNullOrWhiteSpace(postgresConnection))
{
    throw new InvalidOperationException("Database:Provider=Postgres, ali DATABASE_URL nije postavljen.");
}

// U kontejneru SQLite nije trajno rješenje: baza se briše pri svakom redeployu.
// Zato deploy mora koristiti SQL Server ili PostgreSQL.
var runningInContainer = string.Equals(
    builder.Configuration["DOTNET_RUNNING_IN_CONTAINER"], "true", StringComparison.OrdinalIgnoreCase);
if (runningInContainer && providerKey is "sqlite")
{
    throw new InvalidOperationException(
        "Aplikacija radi u kontejneru bez trajne baze. Postavi ConnectionStrings__SqlServer " +
        "(SQL Server) ili DATABASE_URL (PostgreSQL) prije deploya.");
}

builder.Services.AddDbContextFactory<AppDbContext>(options =>
{
    switch (providerKey)
    {
        case "sqlserver":
            options.UseSqlServer(sqlServerConnection);
            break;
        case "postgres":
        case "postgresql":
            options.UseNpgsql(ToNpgsqlConnectionString(postgresConnection!));
            break;
        default:
            options.UseSqlite(sqliteConnection);
            break;
    }
});

// Identity i Data Protection traže scoped AppDbContext, dok servisi i stranice
// koriste fabriku i prave kratkotrajan kontekst po operaciji. Time se izbjegava
// "A second operation was started on this context instance" u Blazor Serveru.
builder.Services.AddScoped<AppDbContext>(sp =>
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

// Lokalno zadržavamo dosadašnje SQLite ključeve na disku da ne mijenjamo
// shemu postojeće baze. U produkciji (SQL Server/Postgres) ključevi idu u bazu
// i preživljavaju redeploy bez filesystem volumena.
var dataProtection = builder.Services.AddDataProtection();
if (providerKey is "sqlserver" or "postgres" or "postgresql")
{
    dataProtection.PersistKeysToDbContext<AppDbContext>();
}
else
{
    var keysPath = builder.Configuration["DataProtection:KeysPath"] ?? "dpkeys";
    Directory.CreateDirectory(keysPath);
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        // Prijavu ručno kontrolišemo u endpointu: dozvoljena je samo nakon potvrde emaila.
        options.SignIn.RequireConfirmedAccount = false;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 8;
        options.User.RequireUniqueEmail = true;

        // Zaštita od pogađanja lozinke.
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddRoles<IdentityRole>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/prijava";
    options.AccessDeniedPath = "/zabranjen-pristup";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
    options.SlidingExpiration = true;

    // Lokalno radi preko HTTP-a, a u produkciji cookie smije ići samo preko HTTPS-a.
    if (!builder.Environment.IsDevelopment())
    {
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    }
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

builder.Services.AddHttpClient();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddSingleton<OrderNotificationService>();
builder.Services.AddScoped<IAppEmailSender, EmailSender>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

await DbInitializer.SeedAsync(app.Services, builder.Configuration);

// Prijava, registracija i potvrda idu kroz obične POST formulacije (ne kroz Blazor krug),
// jer Identity mora da upiše cookie u HttpContext prije nego što odgovor počne.
app.MapPost("/auth/login", async (
    HttpContext context,
    IAntiforgery antiforgery,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IConfiguration configuration) =>
{
    if (!await IsAntiforgeryValidAsync(context, antiforgery))
    {
        return Results.BadRequest("Neispravan ili istekao zahtjev. Osvježite stranicu i pokušajte ponovo.");
    }

    var form = await context.Request.ReadFormAsync();
    var email = form["email"].ToString().Trim();
    if (string.Equals(email, "admin", StringComparison.OrdinalIgnoreCase))
    {
        email = configuration["Admin:Email"] ?? "admin@vizija.ba";
    }

    var password = form["password"].ToString();
    var rememberMe = form["rememberMe"].ToString() is "true" or "on" or "1";
    var returnUrl = form["returnUrl"].ToString();

    var user = await users.FindByEmailAsync(email);
    if (user is null ||
        !(await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)).Succeeded)
    {
        return Results.Redirect(
            $"/prijava?error={Uri.EscapeDataString("Pogrešan email ili lozinka.")}" +
            $"&returnUrl={Uri.EscapeDataString(returnUrl)}");
    }

    if (!await users.IsEmailConfirmedAsync(user))
    {
        // Dok je potvrda emaila isključena, stari naloge bez potvrde
        // automatski aktiviramo pri prijavi da ne bi ostali zaključani.
        if (!configuration.GetValue<bool>("Registration:RequireEmailConfirmation", false))
        {
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
        }
        else
        {
            return Results.Redirect(
                $"/potvrda?email={Uri.EscapeDataString(email)}" +
                $"&error={Uri.EscapeDataString("Prvo potvrdite email adresu kodom koji smo vam poslali.")}");
        }
    }

    await signIn.SignInAsync(user, rememberMe);
    return Results.Redirect(SafeReturnUrl(returnUrl));
});

app.MapPost("/auth/register", async (
    HttpContext context,
    IAntiforgery antiforgery,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IAppEmailSender emailSender,
    IConfiguration configuration) =>
{
    if (!await IsAntiforgeryValidAsync(context, antiforgery))
    {
        return Results.BadRequest("Neispravan ili istekao zahtjev. Osvježite stranicu i pokušajte ponovo.");
    }

    var form = await context.Request.ReadFormAsync();
    var email = form["email"].ToString();
    var password = form["password"].ToString();
    var confirmPassword = form["confirmPassword"].ToString();

    if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
    {
        return Results.Redirect("/registracija?error=" + Uri.EscapeDataString("Lozinke se ne poklapaju."));
    }

    var requireConfirmation = configuration.GetValue<bool>("Registration:RequireEmailConfirmation", false);

    var user = new ApplicationUser
    {
        UserName = email,
        Email = email,
        EmailConfirmed = !requireConfirmation,
        FullName = form["fullName"].ToString().Trim(),
        PhoneNumber = form["phone"].ToString(),
        City = form["city"].ToString(),
        Address = form["address"].ToString()
    };

    var result = await users.CreateAsync(user, password);
    if (!result.Succeeded)
    {
        var message = string.Join(" ", result.Errors.Select(e => e.Description));
        return Results.Redirect("/registracija?error=" + Uri.EscapeDataString(message));
    }

    await users.AddToRoleAsync(user, "Customer");

    if (!requireConfirmation)
    {
        await signIn.SignInAsync(user, isPersistent: false);
        return Results.Redirect("/?registracija=ok");
    }

    await SendConfirmationCodeAsync(users, emailSender, user);
    return Results.Redirect($"/potvrda?email={Uri.EscapeDataString(email)}&sent=true");
});

app.MapPost("/auth/confirm", async (
    HttpContext context,
    IAntiforgery antiforgery,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn) =>
{
    if (!await IsAntiforgeryValidAsync(context, antiforgery))
    {
        return Results.BadRequest("Neispravan ili istekao zahtjev. Osvježite stranicu i pokušajte ponovo.");
    }

    var form = await context.Request.ReadFormAsync();
    var email = form["email"].ToString();
    var code = form["code"].ToString().Trim().Replace(" ", "").Replace("-", "");

    var user = await users.FindByEmailAsync(email);
    if (user is null)
    {
        return Results.Redirect("/potvrda?error=" + Uri.EscapeDataString("Korisnik sa tom adresom ne postoji."));
    }

    var isValid = await users.VerifyUserTokenAsync(user, "Email", "EmailConfirmation", code);
    if (!isValid)
    {
        return Results.Redirect($"/potvrda?email={Uri.EscapeDataString(email)}" +
            "&error=" + Uri.EscapeDataString("Kod nije ispravan ili je istekao. Pošaljite novi."));
    }

    if (!await users.IsEmailConfirmedAsync(user))
    {
        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
    }

    await signIn.SignInAsync(user, isPersistent: false);
    return Results.Redirect("/");
});

app.MapPost("/auth/resend", async (
    HttpContext context,
    IAntiforgery antiforgery,
    UserManager<ApplicationUser> users,
    IAppEmailSender emailSender) =>
{
    if (!await IsAntiforgeryValidAsync(context, antiforgery))
    {
        return Results.BadRequest("Neispravan ili istekao zahtjev. Osvježite stranicu i pokušajte ponovo.");
    }

    var form = await context.Request.ReadFormAsync();
    var email = form["email"].ToString();

    var user = await users.FindByEmailAsync(email);
    if (user is null || await users.IsEmailConfirmedAsync(user))
    {
        return Results.Redirect("/prijava");
    }

    await SendConfirmationCodeAsync(users, emailSender, user);
    return Results.Redirect($"/potvrda?email={Uri.EscapeDataString(email)}&sent=true");
});

app.MapPost("/auth/logout", async (
    HttpContext context,
    IAntiforgery antiforgery,
    SignInManager<ApplicationUser> signIn) =>
{
    if (!await IsAntiforgeryValidAsync(context, antiforgery))
    {
        return Results.BadRequest("Neispravan ili istekao zahtjev. Osvježite stranicu i pokušajte ponovo.");
    }

    await signIn.SignOutAsync();
    return Results.Redirect("/");
});

// Slike artikala čuvaju se u bazi (data URL), pa su dostupne i poslije redeploya.
// Liste ne vraćaju base64, nego samo pozivaju ovaj endpoint po Id artikla.
app.MapGet("/slike/artikal/{id:int}", async (
    HttpContext context,
    int id,
    IDbContextFactory<AppDbContext> dbFactory) =>
{
    await using var db = await dbFactory.CreateDbContextAsync();
    var imageUrl = await db.Products
        .AsNoTracking()
        .Where(p => p.Id == id)
        .Select(p => p.ImageUrl)
        .FirstOrDefaultAsync();

    if (ProductImage.TryParseDataUrl(imageUrl, out var contentType, out var bytes))
    {
        context.Response.Headers.CacheControl = "public, max-age=604800";
        return Results.Bytes(bytes, contentType);
    }

    if (!string.IsNullOrWhiteSpace(imageUrl) && imageUrl.StartsWith('/'))
    {
        return Results.Redirect(imageUrl);
    }

    return Results.NotFound();
});

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

static async Task SendConfirmationCodeAsync(
    UserManager<ApplicationUser> users,
    IAppEmailSender emailSender,
    ApplicationUser user)
{
    // "Email" provider (dio AddDefaultTokenProviders) pravi 6-cifreni TOTP kod
    // vezan za sigurnosni pečat korisnika, pa ne treba dodatna tabela u bazi.
    var code = await users.GenerateUserTokenAsync(user, "Email", "EmailConfirmation");
    var body =
        $"Poštovani/a {user.FullName},\n\n" +
        $"Vaš kod za potvrdu email adrese je: {code}\n\n" +
        "Unesite kod na stranici za potvrdu i nakon toga se možete prijaviti.\n\n" +
        "Kod važi nekoliko minuta. Ako istekne, zatražite novi na istoj stranici.\n\n" +
        "Ako niste tražili potvrdu, zanemarite ovu poruku.\n\n" +
        "Optika Vizija";

    try
    {
        await emailSender.SendAsync(user.Email!, "Potvrdite email adresu - Optika Vizija", body);
        Console.WriteLine($"EMAIL POSLAN: {user.Email}");
    }
    catch (Exception exception)
    {
        Console.WriteLine($"EMAIL GREŠKA za {user.Email}: {exception.GetType().Name}: {exception.Message}");
    }
}

static async Task<bool> IsAntiforgeryValidAsync(HttpContext context, IAntiforgery antiforgery)
{
    try
    {
        await antiforgery.ValidateRequestAsync(context);
        return true;
    }
    catch (AntiforgeryValidationException)
    {
        return false;
    }
}

static string SafeReturnUrl(string? url)
{
    if (string.IsNullOrWhiteSpace(url) || !url.StartsWith('/') || url.StartsWith("//"))
    {
        return "/";
    }

    return url;
}

static string ToNpgsqlConnectionString(string value)
{
    if (!value.Contains("://", StringComparison.Ordinal))
    {
        return value;
    }

    var uri = new Uri(value);
    var userInfo = uri.UserInfo.Split(':', 2);
    var builder = new NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.Port > 0 ? uri.Port : 5432,
        Database = uri.AbsolutePath.TrimStart('/'),
        Username = Uri.UnescapeDataString(userInfo[0]),
        Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty,
        SslMode = SslMode.Require
    };

    return builder.ConnectionString;
}
