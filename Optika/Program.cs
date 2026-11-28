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

// Prijava i registracija idu kroz obične POST formulacije (ne kroz Blazor krug),
// jer Identity mora da upiše cookie u HttpContext prije nego što odgovor počne.
app.MapPost("/auth/login", async (HttpContext context, SignInManager<ApplicationUser> signIn) =>
{
    var form = await context.Request.ReadFormAsync();
    var email = form["email"].ToString();
    var password = form["password"].ToString();
    var rememberMe = form["rememberMe"].ToString() is "true" or "on" or "1";
    var returnUrl = form["returnUrl"].ToString();

    var result = await signIn.PasswordSignInAsync(email, password, rememberMe, lockoutOnFailure: false);
    if (!result.Succeeded)
    {
        return Results.Redirect(
            $"/prijava?error={Uri.EscapeDataString("Pogrešan email ili lozinka.")}" +
            $"&returnUrl={Uri.EscapeDataString(returnUrl)}");
    }

    return Results.Redirect(SafeReturnUrl(returnUrl));
});

app.MapPost("/auth/register", async (
    HttpContext context,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn) =>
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
    await signIn.SignInAsync(user, isPersistent: false);
    return Results.Redirect("/");
});

app.MapPost("/auth/logout", async (SignInManager<ApplicationUser> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.Redirect("/");
});

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

static string SafeReturnUrl(string? url)
{
    if (string.IsNullOrWhiteSpace(url) || !url.StartsWith('/') || url.StartsWith("//"))
    {
        return "/";
    }

    return url;
}
