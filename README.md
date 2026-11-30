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

## Potvrda emaila pri registraciji

Kupac se registruje Email adresom, dobija 6-cifreni kod i tek nakon unosa koda može da se prijavi. Kod se ne čuva u bazi — generiše se ugrađenim Identity TOTP providerom vezanim za korisnikov sigurnosni pečat i važi nekoliko minuta. Na stranici `/potvrda` može se zatražiti novi kod.

Bez podešavanja kod se ne šalje, već se ispisuje u konzolu (`SMTP nije podešen ... kod ...`).

**Preporučeno za Railway:** Railway blokira odlazne SMTP portove (587/465), pa se koristi Resend HTTPS API. Napravi besplatni nalog na <https://resend.com>, generiši API ključ i dodaj u Railway → Variables:

```text
Resend__ApiKey=re_...
Resend__From=Optika Vizija <onboarding@resend.dev>
```

Testni pošiljalac `onboarding@resend.dev` može slati samo na email kojim si otvorila Resend nalog. Za slanje kupcima potvrdom domena postavi `Resend__From=Optika Vizija <potvrda@tvoj-domen.ba>`.

SMTP se i dalje može koristiti lokalno (gdje port 587 nije blokiran):

```text
Smtp__Host=smtp.gmail.com
Smtp__Port=587
Smtp__User=tvoj-mail@gmail.com
Smtp__Password=app-lozinka
Smtp__From=tvoj-mail@gmail.com
```

Za Gmail koristi *App password*, ne običnu lozinku naloga. Ako je `Resend__ApiKey` postavljen, ima prioritet nad SMTP-om.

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

## Deploy na Railway

Repo sadrži `Dockerfile`, pa Railway koristi Docker build (ne automatsku detekciju rješenja).

1. Novi projekat → **Deploy from GitHub repo** → `Andreea357/Optika-Vizija`.
2. U *Variables* obavezno dodaj:

```text
Admin__Password=tvoja-jaka-lozinka
```

3. U *Settings → Volumes* dodaj volumen mountovan na `/data` da baza `vizija.db` i Data Protection ključevi (`/data/dpkeys`) ostanu sačuvani pri redeployu. Bez toga će antiforgery tokeni i prijave isticati pri svakom novom deployu.
4. U *Settings → Domains* generiši `*.railway.app` domen ili poveži svoj.

Ako ne dodaš volumen, baza radi ali se briše pri svakom novom deployu. Slike uploadovane preko admin panela čuvaju se u `wwwroot/slike` unutar kontejnera i takođe se brišu pri redeployu, osim ako se taj folder takođe ne mountuje na volumen.

Lokalno se i dalje koristi `Optika.sln` / `Optika/Optika.csproj`; stari `.slnx` je uklonjen jer ga .NET 8 SDK ne podržava.
