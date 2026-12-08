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

- **Korisničko ime:** `admin` (ili `admin@vizija.ba`)
- **Lozinka:** `Vizija2026!`

Lozinka se postavlja pri svakom pokretanju u `DbInitializer.cs`, pa radi i na lokalnoj bazi i na Railwayju bez dodatnih varijabli. Za produkciju je obavezno promijeni.

Nakon prijave u meniju se pojavljuje **Admin**. Tamo možeš dodavati, mijenjati i arhivirati artikle, uređivati kategorije i mijenjati status porudžbina. Prilikom dodavanja artikla biraš kategoriju (naočare, sunčane naočare, kontaktna sočiva, dodaci), cijenu, opis, zalihu, status i sliku.

## Obavještenje o novoj porudžbini

Obavještenje ne zavisi od emaila i radi odmah nakon što kupac klikne **Pošalji porudžbinu**:

- u zaglavlju, pored linka **Admin**, pojavljuje se crveni brojač novih porudžbina;
- u otvorenoj admin sesiji pojavljuje se toast sa brojem porudžbine, kupcem i iznosom, sa direktnim linkom **Otvori**;
- broj na dashboardu (**Nove porudžbine**) ažurira se uživo, bez refresha stranice;
- kada admin promijeni status porudžbine, brojač se automatski smanjuje.

Obavještenja se šalju svim trenutno otvorenim admin sesijama preko Blazor Server signala. Ako admin nije trenutno prijavljen, porudžbina je i dalje sačuvana, a brojač će biti tačan pri sljedećoj prijavi.

## Registracija korisnika

Registracija radi **bez emaila**. U `appsettings.json` je podrazumijevano:

```json
"Registration": {
  "RequireEmailConfirmation": false
}
```

Kada je `false`, kupac se registruje, dobija ulogu `Customer` i odmah je prijavljen — ne čeka se kod iz emaila. Stari nalozi koji su ostali nepotvrđeni automatski se aktiviraju pri sljedećoj prijavi.

### Kada email profunkcioniše

Nakon što verificuješ domen u Resendu i riješiš ključ, možeš ponovo uključiti potvrdu:

```text
Registration__RequireEmailConfirmation=true
Resend__ApiKey=re_...
Resend__From=Optika Vizija <potvrda@tvoj-domen.ba>
```

Tada kupac dobija 6-cifreni kod na stranici `/potvrda`. Kod se generiše ugrađenim Identity TOTP providerom, ne čuva se u bazi i važi nekoliko minuta.

Railway blokira odlazne SMTP portove (587/465), pa se u produkciji koristi Resend HTTPS API. Testni pošiljalac `onboarding@resend.dev` može slati samo na email kojim je otvoren Resend nalog; za ostale kupce obavezno je verifikovati domen. Lokalno se može koristiti i SMTP (`Smtp__Host`, `Smtp__Port`, `Smtp__User`, `Smtp__Password`, `Smtp__From`), uz Gmail *App password*. Ako je `Resend__ApiKey` postavljen, ima prioritet nad SMTP-om.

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
2. Admin pristup koristi fiksne demo podatke iz `DbInitializer.cs` (`admin` / `Vizija2026!`), pa `Admin__Password` nije obavezan.
3. Poveži **trajnu bazu van kontejnera** (vidi dolje). U kontejneru SQLite nije dozvoljen jer se briše pri svakom redeployu.
4. U *Settings → Domains* generiši `*.railway.app` domen ili poveži svoj.

### Trajna baza (SQL Server ili PostgreSQL)

**SQL Server** — u Railway varijable dodaj:

```text
ConnectionStrings__SqlServer=Server=tvoj-server,1433;Database=OptikaVizija;User Id=korisnik;Password=lozinka;TrustServerCertificate=True;Encrypt=True
```

**PostgreSQL** — dovoljno je dodati `DATABASE_URL` (Railway ga automatski postavlja za Postgres servis), npr.:

```text
DATABASE_URL=postgresql://korisnik:lozinka@host:5432/railway
```

Ako su postavljena oba, SQL Server ima prioritet. Može se eksplicitno izabrati i sa `Database__Provider=SqlServer` ili `Database__Provider=Postgres`.

Pri prvom pokretanju aplikacija sama kreira sve tabele u izabranoj bazi, uključujući `DataProtectionKeys`, pa registracije, porudžbine i prijave ostaju sačuvani i poslije novog deploya. Lokalno se i dalje koristi SQLite (`Optika/vizija.db`) i ključevi u `dpkeys/`.

Slike uploadovane preko admin panela čuvaju se u `wwwroot/uploads` unutar kontejnera i brišu se pri redeployu; ako je to potrebno, mountuj volumen na `/app/wwwroot/uploads`. Ugrađene slike (logo i placeholderi) ostaju u `/app/wwwroot/slike` i ne smiju se prekrivati volumeno. Ako slika iz baze ne postoji na disku, stranice prikazuju `/slike/proizvod.svg`.

Lokalno se i dalje koristi `Optika.sln` / `Optika/Optika.csproj`; stari `.slnx` je uklonjen jer ga .NET 8 SDK ne podržava.
