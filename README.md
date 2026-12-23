# WebMaker

Dit eget salgsværktøj til hjemmesider: find danske virksomheder uden hjemmeside, vurdér hvad de kan betale, ring dem op – og lav en færdig, fungerende hjemmeside til dem **mens du har dem i telefonen**.

> Skriv `lav website til frisør carl` i feltet øverst → siden bygges på et sekund, linket kopieres, og du kan sende det på sms med det samme.

## Hvad systemet kan

| Område | Funktion |
|---|---|
| **Find kunder** | Henter virksomheder fra **CVR** (Erhvervsstyrelsen), **OpenStreetMap** og **CSV** (fx Overture Maps) – også for en hel region. Sorterer efter lead-score, pris, region, by, postnummer eller branche. |
| **Filtre** | **Region, by og branche** kan hver især til- (✓ vis kun) og fravælges (✕ skjul) – fx *Syddanmark*, uden *Odense M*, kun *frisør + restaurant*. Hver mulighed viser antal virksomheder. Filtrene ligger i URL'en, så en søgning kan gemmes som bogmærke. |
| **Hjemmesidetjek** | Tjekker om den kendte hjemmeside virker/er parkeret, prøver domænet fra virksomhedens e-mail og gætter domæner ud fra navnet (`frisorcarl.dk`, `frisoer-carl.dk` …). Status: *ingen*, *kun sociale medier*, *virker ikke*, *muligvis*, *har*. |
| **Økonomi** | Henter seneste årsrapport (XBRL/iXBRL) fra Erhvervsstyrelsen: omsætning, bruttofortjeneste, resultat, egenkapital, ansatte. |
| **Prisvurdering** | Foreslår opstartspris og månedspris ud fra branche, ansatte, bruttofortjeneste og hjemmesidestatus – med begrundelse. Lead-score 0-100. |
| **Site-generator** | 19 branche-skabeloner (frisør, restaurant, elektriker, VVS, tømrer, klinik …) med tekster, ydelser, åbningstider, kort, kontaktformular og mobil “Ring”-knap. Valgfrit AI-tekster via Anthropic. |
| **Offentlige sider** | `/s/{slug}` – virker fra dag ét. Udkast får banner + `noindex`. Kundens eget domæne kan kobles på. Du kan se, når ejeren åbner linket. |
| **Kort** | Alle virksomheder på et kort (OpenStreetMap) med navne, farvet efter hjemmesidestatus, med samme filtre som listen. Klik for kundekort eller ✨ Lav side. CVR- og CSV-adresser uden koordinater får en placering via Nominatim (gratis, 1 opslag/sek. i baggrunden). |
| **CRM** | Log opkald med ét klik (Intet svar / Ring tilbage / Interesseret / Tilbud / Solgt / Nej tak / Ring ikke), opfølgning, pipeline, telefonmanuskript og sms/e-mail-skabeloner med link. |
| **Aftaler** | Tilbud → aktiv kunde (gør siden online automatisk), MRR og omsætning. |
| **Overholdelse** | Reklamebeskyttede virksomheder springes over/markeres “Ring ikke”. E-mail kræver afkrydset samtykke. |

## Teknologi

- **Backend:** C# / ASP.NET Core 8 (minimal API), EF Core 8, **SQL Server** (SQLite understøttes til hurtig test)
- **Frontend:** React 19 + TypeScript + Vite
- Én server i produktion: frontend bygges ind i `backend/WebMaker.Api/wwwroot`

```
backend/
  WebMaker.Api/
    Data/            Entiteter + AppDbContext
    Endpoints/       API (businesses, sites, deals, imports, command, auth) + offentlige sider
    Services/
      Sources/       CvrClient, CvrApiDkClient, OverpassClient (OSM), CsvImporter
      Financials/    FinancialsClient + XbrlParser
      WebsiteCheck/  WebsiteChecker
      Pricing/       PriceEstimator
      Sites/         SiteBuilder, SiteRenderer, AiCopywriter, SiteService
      Commands/      "lav website til …"
      Import/        Baggrundsjobs
      Outreach/      Manuskript, sms, e-mail
  WebMaker.Tests/    xUnit-tests
frontend/            React-admin
```

## Kom i gang (lokalt)

**Krav:** .NET 8 SDK, Node 20+, SQL Server (lokal, SSMS/LocalDB eller Docker).

### 1. Database

Med Docker:
```bash
docker compose up -d sql
```
Eller brug din egen SQL Server og ret `ConnectionStrings:DefaultConnection` i `backend/WebMaker.Api/appsettings.json`.

Vil du bare prøve uden SQL Server, så sæt `"Database": { "Provider": "Sqlite" }`.

### 2. Migrationer

Databaseskemaet styres med EF Core-migrationer i `backend/WebMaker.Api/Migrations`. De køres automatisk ved opstart – du skal ikke gøre noget for at komme i gang.

Databaser fra før migrationerne (oprettet med `EnsureCreated`) opdages automatisk: `Initial` markeres som kørt, og kun de nyere migrationer køres. Data bevares.

Når du ændrer modellen (`Data/Entities.cs`/`AppDbContext.cs`), laver du en ny migration:
```bash
dotnet tool restore                      # installerer dotnet-ef 8.0.11 fra dotnet-tools.json (én gang)
cd backend/WebMaker.Api
dotnet ef migrations add NavnPaaAendringen
```
SQLite (kun til hurtig test) bruger ikke migrationerne, men opretter tabellerne direkte. Slet test-databasefilen, når modellen ændres.

### 3. Indstillinger

Hemmeligheder holdes ude af git med user-secrets:
```bash
cd backend/WebMaker.Api
dotnet user-secrets set "WebMaker:AdminPassword" "et-godt-kodeord"
dotnet user-secrets set "WebMaker:Seller:Name" "Mahmoud"
dotnet user-secrets set "WebMaker:Seller:Phone" "12 34 56 78"
dotnet user-secrets set "WebMaker:Cvr:Username" "..."        # valgfri
dotnet user-secrets set "WebMaker:Cvr:Password" "..."        # valgfri
dotnet user-secrets set "WebMaker:Ai:AnthropicApiKey" "..."  # valgfri
```
I Development er adgangskoden `skift-mig`, hvis du ikke sætter en.

### 4. Start

```bash
# Terminal 1 – API på http://localhost:5012
cd backend/WebMaker.Api && dotnet run

# Terminal 2 – frontend på http://localhost:5173
cd frontend && npm install && npm run dev
```
Åbn http://localhost:5173 og log ind.

### Tests
```bash
cd backend && dotnet test
```

## Datakilder

| Kilde | Kræver | Bedst til |
|---|---|---|
| **OpenStreetMap** (Overpass) | Intet | Butikker, frisører, restauranter, klinikker – ofte med adresse, telefon og åbningstider. Område angives som i OSM, fx `Odense Kommune`. |
| **CVR System-til-system** | Gratis brugernavn/adgangskode fra Erhvervsstyrelsen ([ansøg her](https://datacvr.virk.dk/artikel/system-til-system-adgang-til-cvr-data)) | Alle registrerede virksomheder pr. branchekode og postnummer, inkl. telefon, ansatte, startdato og reklamebeskyttelse. Filtrerer dem uden registreret hjemmeside. |
| **cvrapi.dk** | Intet (begrænset antal opslag/dag) | Enkeltopslag – bruges af "Berig fra CVR" og når kommandoen ikke finder virksomheden i databasen. |
| **Regnskaber** | Intet (offentligt) | Bruttofortjeneste mv. for ApS/A/S. Enkeltmandsvirksomheder har ingen offentlige regnskaber. |
| **CSV** | – | Egne lister, Excel eller Overture Maps. |
| **Postnumre og byer** | Intet (indbygget) | By-filteret og regioner for alle 600+ danske postdistrikter. Data fra [GeoNames](https://www.geonames.org) (CC BY 4.0) i `Data/postnumre.json`. |

**Søg på Find kunder:** Vælg region eller by (og gerne branche) og tryk **🔍 Søg**. Så vises dine egne virksomheder, og nye hentes fra OpenStreetMap (og CVR, hvis adgangen er sat op) for området. Samme søgning hentes højst én gang i døgnet. OpenStreetMaps gratis servere er ofte overbelastede, så appen prøver flere servere og forsøger igen, før den giver op.

### Overture Maps → CSV (valgfrit)
Med [DuckDB](https://duckdb.org) kan du trække alle danske steder uden hjemmeside ud (find seneste release på docs.overturemaps.org):
```sql
INSTALL spatial; LOAD spatial; INSTALL httpfs; LOAD httpfs; SET s3_region='us-west-2';
COPY (
  SELECT names.primary AS name, categories.primary AS category, phones[1] AS phone,
         socials[1] AS facebook, addresses[1].freeform AS street, addresses[1].postcode AS postnr,
         addresses[1].locality AS city, ST_Y(geometry) AS lat, ST_X(geometry) AS lon
  FROM read_parquet('s3://overturemaps-us-west-2/release/<RELEASE>/theme=places/type=place/*', hive_partitioning=1)
  WHERE bbox.xmin BETWEEN 8.0 AND 15.3 AND bbox.ymin BETWEEN 54.5 AND 57.8
    AND addresses[1].country = 'DK' AND (websites IS NULL OR len(websites) = 0)
) TO 'overture_dk.csv' (HEADER, DELIMITER ';');
```
Upload filen under **Hent data → CSV**. Overtures engelske kategorier (fx `hair_salon`) oversættes automatisk.

## Hjemmesidetjek (verifikation af leads)

Præcision før mængde: et lead markeres kun som **Ingen hjemmeside fundet**, når alle kilder er gennemgået. Hvert tjek gemmes med dokumentation, som du ser under fanen **🔎 Hjemmesidetjek** på virksomheden. Dokumentationen viser kilder, undersøgte domæner, søgninger, vurderede sider, matchscore og begrundelse.

**Find kunder og kortet viser kun bekræftede leads** (Ingen hjemmeside fundet / Kun sociale medier). Et svar er kun bekræftet, når:

- virksomheden er fundet i CVR (`RequireCvrForNoWebsite`),
- mindst 2 uafhængige websøgninger er gennemført: navn + by, telefonnummer eller navn + adresse (`MinSearchesForNoWebsite`),
- ingen websøgning eller DNS-opslag fejlede, og intet muligt website blev fundet.

Ellers bliver svaret **Usikker** og vises ikke. Reglerne kan slås fra med `WebMaker:Verification:StrictNoWebsite=false`.

| Status | Betydning |
|---|---|
| Ikke tjekket (NOT_CHECKED) | Tjekket er ikke kørt endnu |
| Har hjemmeside (WEBSITE_FOUND) | En hjemmeside er verificeret med mindst ét entydigt match: CVR, telefon, adresse med husnummer, e-mail eller placering inden for 150 m. Navnelighed alene er aldrig nok |
| Ingen hjemmeside fundet (NO_WEBSITE_FOUND) | Kendt URL, e-mail-domæne, gættede domæner og websøgning er gennemgået uden fund |
| Kun sociale medier/platforme (SOCIAL_ONLY) | Kun Facebook/Instagram eller booking-/portalprofiler |
| Usikker (UNCERTAIN) | Muligt website uden entydigt match, eller websøgning er ikke udført |
| Tjek fejlede (CHECK_FAILED) | Netværks-, DNS- eller søgefejl. Kør tjekket igen |
| Hjemmeside virker ikke | Den kendte hjemmeside er parkeret, svarer ikke, eller domænet findes ikke |

Tjekket kører i denne rækkefølge:
1. **CVR-match.** Viser den faktiske branche og selskabsform via cvrapi.dk (højst 40 opslag pr. dag).
2. **Frasortering.** Foreninger, myndigheder og lignende sorteres fra.
3. **Kendt hjemmeside.**
4. **E-mail-domæne.**
5. **Gættede domæner.** DNS slås op via Cloudflare DNS-over-HTTPS, ikke via internetudbyderens DNS.
6. **Websøgning med Brave Search API.**
7. **Sammenligning med stamdata.** Adressen på en fundet side slås op og sammenlignes med virksomhedens placering.

**Websøgning:** Opret en nøgle på [api-dashboard.search.brave.com](https://api-dashboard.search.brave.com) og sæt den som miljøvariabel eller user-secret:

```powershell
dotnet user-secrets set BRAVE_SEARCH_API_KEY "<din nøgle>" --project backend/WebMaker.Api
```

Uden nøglen kører systemet stadig, men leads bliver **Usikker** i stedet for **Ingen hjemmeside fundet**. Det kan slås fra med `WebMaker:Verification:RequireWebSearchForNoWebsite = false`.

Søgeresultater caches kun kortvarigt i hukommelsen, fordi Braves vilkår ikke tillader lagring. Databasen gemmer kun forespørgsler, URL'er og egne vurderinger. Forbruget tælles pr. måned (`Brave:MonthlyBudget`, standard 1000).

**Frasortering:** Andelsboligforeninger (A/B), ejerforeninger (E/F), grundejer- og haveforeninger, boligselskaber og offentlige myndigheder skjules som standard i lister og på kortet. Reglerne kan erstattes i `appsettings.json` under `WebMaker:Verification:Exclusion` med `NameRules`, `IndustryCodes`, `IndustryTexts` og `CompanyForms`. De nye regler anvendes på alle virksomheder ved næste opstart. En enkelt virksomhed kan medtages med **Medtag alligevel**.

## Arbejdsgangen

1. **Hent data** – fx OSM "Odense Kommune", CVR branche *Frisør* i region *Syddanmark*, eller postnr. 5000-5299. Hjemmesider tjekkes automatisk.
   Region udledes af kommune (præcist) eller postnummer.
2. **Find kunder** – filtrér "Kun relevante leads" + "Har telefonnummer". Højeste score øverst.
3. **Ring op** – manuskriptet står på kundekortet. Spørg om du må sende linket.
4. **Lav siden live** – skriv `lav website til <navn>` (eller klik ✨). Linket kopieres; tryk 💬 for sms.
5. **Log udfaldet** med ét klik. Opfølgninger dukker op på Overblik – sammen med hvem der har åbnet deres link i dag.
6. **Solgt** → "Solgt!" på kundekortet. Siden går online, og MRR opdateres.
7. **Eget domæne** – kunden køber domænet i eget navn; peg DNS på din server og skriv domænet ind under siden.

### Kommandoer
```
lav website til frisør carl
lav en hjemmeside til pizzeria roma i odense
lav ny website til tømrer hansen med ai     (ny version + AI-tekster)
frisør carl                                  (kort form)
```
Findes flere mulige, vises en liste. Findes ingen, slås navnet op i CVR og oprettes.

## Regler du skal kende

- **Markedsføringsloven § 10:** uopfordrede e-mails og sms'er med markedsføring kræver forudgående samtykke – **også til virksomheder**. Telefonopkald til virksomheder er som udgangspunkt tilladt. Derfor: ring først, send link når ejeren siger ja. E-mailknappen er spærret, indtil "Samtykke til e-mail" er sat.
- **Reklamebeskyttelse i CVR** respekteres automatisk.
- **Domæner** bør registreres i kundens eget navn.
- Skabelonernes **priser på ydelser er eksempler** – ret dem sammen med kunden.

Dette er ikke juridisk rådgivning – tjek selv reglerne, før du går i gang.

## Produktion

```bash
WEBMAKER_ADMIN_PASSWORD=... WEBMAKER_SELLER_NAME="Mahmoud" docker compose up -d --build
```
Eller byg manuelt: `cd frontend && npm run build` (lægger appen i `wwwroot`), derefter `dotnet publish`.
Sæt `WebMaker:PublicBaseUrl` til din offentlige adresse (fx `https://webmaker.dk`) – den bruges i alle links til kunder. Kør bag HTTPS (fx Caddy/Nginx/Azure App Service). Til kunders egne domæner skal din reverse proxy tage imod alle værtsnavne og videresende `Host`-headeren.
