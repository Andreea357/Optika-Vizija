using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Optika.Components;
using Optika.Data;
using Optika.Models;
using Optika.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=vizija.db";

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        // Prijavu ručno kontrolišemo u endpointu: dozvoljena je samo nakon potvrde emaila.
        options.SignIn.RequireConfirmedAccount = false;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 6;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddRoles<IdentityRole>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/prijava";
    options.AccessDeniedPath = "/prijava";
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<IAppEmailSender, EmailSender>();

var app = builder.Build();

Func<string?, string> mask = value => string.IsNullOrWhiteSpace(value) ? "PRAZNO" : $"postavljeno({value.Length})";
app.Logger.LogInformation(
    "SMTP DIJAGNOSTIKA: Host={Host}, Port={Port}, From={From}, User={User}, Password={Password}",
    mask(builder.Configuration["Smtp:Host"] ?? Environment.GetEnvironmentVariable("Smtp__Host")),
    builder.Configuration["Smtp:Port"] ?? Environment.GetEnvironmentVariable("Smtp__Port") ?? "default(587)",
    mask(builder.Configuration["Smtp:From"] ?? Environment.GetEnvironmentVariable("Smtp__From")),
    mask(builder.Configuration["Smtp:User"] ?? Environment.GetEnvironmentVariable("Smtp__User")),
    mask(builder.Configuration["Smtp:Password"] ?? Environment.GetEnvironmentVariable("Smtp__Password")));

var envKeys = Environment.GetEnvironmentVariables();
var relevantKeys = envKeys.Keys.Cast<string>()
    .Where(key => key.Contains("smtp", StringComparison.OrdinalIgnoreCase)
               || key.Contains("admin", StringComparison.OrdinalIgnoreCase)
               || key.StartsWith("RAILWAY", StringComparison.OrdinalIgnoreCase))
    .OrderBy(key => key)
    .ToArray();
app.Logger.LogInformation(
    "ENV DIJAGNOSTIKA: ukupno={Count}, relevantni={Keys}",
    envKeys.Count,
    string.Join(", ", relevantKeys));

app.Logger.LogInformation(
    "RAILWAY KONTEKST: project={Project}, service={Service}, environment={Environment}",
    Environment.GetEnvironmentVariable("RAILWAY_PROJECT_NAME"),
    Environment.GetEnvironmentVariable("RAILWAY_SERVICE_NAME"),
    Environment.GetEnvironmentVariable("RAILWAY_ENVIRONMENT_NAME"));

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
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn) =>
{
    var form = await context.Request.ReadFormAsync();
    var email = form["email"].ToString();
    var password = form["password"].ToString();
    var rememberMe = form["rememberMe"].ToString() is "true" or "on" or "1";
    var returnUrl = form["returnUrl"].ToString();

    var user = await users.FindByEmailAsync(email);
    if (user is null ||
        !(await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: false)).Succeeded)
    {
        return Results.Redirect(
            $"/prijava?error={Uri.EscapeDataString("Pogrešan email ili lozinka.")}" +
            $"&returnUrl={Uri.EscapeDataString(returnUrl)}");
    }

    if (!await users.IsEmailConfirmedAsync(user))
    {
        return Results.Redirect(
            $"/potvrda?email={Uri.EscapeDataString(email)}" +
            $"&error={Uri.EscapeDataString("Prvo potvrdite email adresu kodom koji smo vam poslali.")}");
    }

    await signIn.SignInAsync(user, rememberMe);
    return Results.Redirect(SafeReturnUrl(returnUrl));
});

app.MapPost("/auth/register", async (
    HttpContext context,
    UserManager<ApplicationUser> users,
    IAppEmailSender emailSender) =>
{
    var form = await context.Request.ReadFormAsync();
    var email = form["email"].ToString();
    var password = form["password"].ToString();
    var confirmPassword = form["confirmPassword"].ToString();

    if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
    {
        return Results.Redirect("/registracija?error=" + Uri.EscapeDataString("Lozinke se ne poklapaju."));
    }

    var user = new ApplicationUser
    {
        UserName = email,
        Email = email,
        EmailConfirmed = false,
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
    await SendConfirmationCodeAsync(users, emailSender, user);

    return Results.Redirect($"/potvrda?email={Uri.EscapeDataString(email)}&sent=true");
});

app.MapPost("/auth/confirm", async (
    HttpContext context,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn) =>
{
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
    UserManager<ApplicationUser> users,
    IAppEmailSender emailSender) =>
{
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

app.MapPost("/auth/logout", async (SignInManager<ApplicationUser> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.Redirect("/");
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

    await emailSender.SendAsync(user.Email!, "Potvrdite email adresu - Optika Vizija", body);
}

static string SafeReturnUrl(string? url)
{
    if (string.IsNullOrWhiteSpace(url) || !url.StartsWith('/') || url.StartsWith("//"))
    {
        return "/";
    }

    return url;
}
