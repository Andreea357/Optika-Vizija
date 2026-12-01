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
2. Admin pristup koristi fiksne demo podatke iz `DbInitializer.cs` (`admin` / `Vizija2026!`), pa `Admin__Password` nije obavezan.

3. U *Settings → Volumes* dodaj volumen mountovan na `/data` da baza `vizija.db` i Data Protection ključevi (`/data/dpkeys`) ostanu sačuvani pri redeployu. Bez toga će antiforgery tokeni i prijave isticati pri svakom novom deployu.
4. U *Settings → Domains* generiši `*.railway.app` domen ili poveži svoj.

Ako ne dodaš volumen, baza radi ali se briše pri svakom novom deployu. Slike uploadovane preko admin panela čuvaju se u `wwwroot/slike` unutar kontejnera i takođe se brišu pri redeployu, osim ako se taj folder takođe ne mountuje na volumen.

Lokalno se i dalje koristi `Optika.sln` / `Optika/Optika.csproj`; stari `.slnx` je uklonjen jer ga .NET 8 SDK ne podržava.
