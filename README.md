# Optika Vizija

Web aplikacija za optičku radnju „Vizija“: katalog artikala, korisnički nalozi, korpa, porudžbine sa plaćanjem pouzećem i dostavom širom Bosne i Hercegovine, plus admin panel za upravljanje artiklima, kategorijama i porudžbinama.

## Tehnologija

- C# / Blazor Web App (Interactive Server), .NET 8
- ASP.NET Core Identity (kupci i admin uloga)
- SQLite + EF Core (baza se kreira i popunjava testnim podacima pri prvom pokretanju)

## Pokretanje

Potreban je .NET 8 SDK (`global.json` fiksira verziju `8.0.101`).

```powershell
cd C:\Users\Andrea\Desktop\Optika
dotnet run --project Optika/Optika.csproj
```

Aplikacija se otvara na adresi koju ispiše konzola (npr. `https://localhost:5001`).

## Admin pristup

Admin korisnik se kreira automatski pri prvom pokretanju. Lozinka se **ne čuva u repozitoriju**:

- ako je `Admin:Password` u `appsettings.json` prazno, aplikacija generiše nasumičnu lozinku i ispisuje je u konzoli:
  `ADMIN PRISTUP: admin@vizija.ba / <lozinka>`
- lozinku možeš postaviti i varijablom okruženja:

```powershell
$env:Admin__Password = "tvoja-lozinka"
dotnet run --project Optika/Optika.csproj
```

Admin email se mijenja u `appsettings.json` (`Admin:Email`).

## Podešavanja

- `Shipping:Cost` u `appsettings.json` — fiksna tarifa dostave (podrazumijevano `10.00 KM`).
- Kontakt podaci (telefon, adresa, radno vrijeme) nalaze se u `Optika/Components/Layout/MainLayout.razor` i mijenjaju se ručno.

## Statusi porudžbine

`Nova` → `UPripremi` → `Poslato` → `Isporuceno`, uz mogućnost `Otkazano`. Status mijenja admin u panelu za detalje porudžbine.

## Git profil

Repo koristi isključivo lični profil postavljen lokalno (`.git/config`):

```text
user.name  = Andreea
user.email = stevanovicandrea998@gmail.com
```

Globalni profil na mašini nije mijenjan.
