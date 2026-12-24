# PolishOpenData

**Biblioteki .NET i serwer MCP dla polskich rejestrów publicznych** — dane firm z KRS, Biała Lista podatników VAT ze sprawdzaniem rachunków (online albo offline na podstawie pliku płaskiego MF), klient rejestru GUS REGON (tylko biblioteka), wyszukiwanie działek ewidencyjnych (ULDK), geokodowanie adresów (UUG) i ceny transakcyjne nieruchomości (RCN) z GUGiK, statystyki rejestracji pojazdów (CEPiK) oraz walidacja offline NIP, REGON, numeru KRS, NRB i numeru księgi wieczystej (KW).

🇬🇧 [English version](https://github.com/JacekSmi/PolishOpenData/blob/main/README.md)

> Projekt nieoficjalny. Niezwiązany z Ministerstwem Sprawiedliwości, Ministerstwem Finansów ani innym organem publicznym. Wyniki mają charakter informacyjny i nie stanowią porady prawnej ani podatkowej; miarodajnym źródłem są same rejestry.

## Pakiety

| Pakiet | Zawartość |
|---|---|
| `PolishOpenData.Core` | Typy wartości offline: `Nip`, `Regon`, `KrsNumber`, `Nrb`, `KwNumber` (+ oficjalna tabela kodów sądów) |
| `PolishOpenData.Krs` | API KRS: odpis aktualny i pełny, podmioty wykreślone, dzienny biuletyn zmian, podsumowanie |
| `PolishOpenData.BialaLista` | Wykaz podatników VAT: status, sprawdzenie rachunku z identyfikatorem zapytania, zapytania zbiorcze, ochrona limitu dziennego |
| `PolishOpenData.BialaLista.Offline` | Sprawdzanie rachunków offline na podstawie dziennego pliku płaskiego Ministerstwa Finansów: bez limitu zapytań, wiele par naraz, bez identyfikatora zapytania |
| `PolishOpenData.Regon` | GUS REGON (BIR1.2): wyszukiwanie po NIP/REGON/KRS, zapytania zbiorcze po 20, pełne raporty, sesja i ogranicznik zapytań; wymaga własnego, bezpłatnego klucza GUS |
| `PolishOpenData.Ceidg` | CEIDG v3 (rejestr jednoosobowych działalności): wpisy po NIP, REGON lub identyfikatorze ze statusem, datami, adresem i PKD; wymaga własnego bezpłatnego tokenu API |
| `PolishOpenData.Bdl` | GUS Bank Danych Lokalnych: jednostki (województwa, powiaty, gminy), wyszukiwanie wskaźników, wartości po latach (ludność, bezrobocie, budżety...); bez klucza |
| `PolishOpenData.Cepik` | Statystyki rejestracji pojazdów z CEPiK: liczby pojazdów według województwa i okresu rejestracji, z filtrami po marce, paliwie, rodzaju pojazdu i nie tylko; strony z pojazdami i słowniki; bez klucza |
| `PolishOpenData.Eli` | Akty prawne (API ELI Sejmu): wyszukiwanie w Dzienniku Ustaw i Monitorze Polskim, status, teksty jednolite i zmiany, pojedynczy artykuł jako zwykły tekst ze źródłem; bez klucza |
| `PolishOpenData.Sejm` | API Sejmu: procesy legislacyjne i druki z powstałym aktem (id ELI), głosowania z wynikiem klubów, kluby i komisje; głosy posłów i składy tylko na żądanie; bez klucza |
| `PolishOpenData.Geo.Core` | Typowane współrzędne polskie: `Pl1992Point` (EPSG:2180) i `Wgs84Point` z wbudowaną konwersją, `Pl1992Bbox`, `ParcelId` (identyfikator działki TERYT) |
| `PolishOpenData.Uldk` | ULDK GUGiK: działka ewidencyjna po identyfikatorze, po punkcie albo po nazwie obrębu i numerze, z granicą w WKT |
| `PolishOpenData.Geo.Nts` | Opcjonalny adapter NetTopologySuite: `ParcelGeometry.ToNtsGeometry()` i `ToNtsPoint()` do liczenia pola, części wspólnej, bufora i odległości na działkach |
| `PolishOpenData.Uug` | UUG GUGiK: geokodowanie polskiego adresu do punktu WGS-84 z dokładnością dopasowania oraz najbliższy adres dla punktu |
| `PolishOpenData.Rcn` | RCN GUGiK (Rejestr Cen Nieruchomości): transakcje nieruchomościami (lokale, działki, budynki) na wskazanym obszarze i w wybranym okresie, ze statystyką ceny za m² |
| `PolishOpenData.Mcp` | Serwer MCP dla asystentów AI: dane firmy (REGON, KRS, CEIDG), Biała Lista i sprawdzanie rachunku (online i offline), odpisy KRS, działki, geokodowanie adresów i ceny nieruchomości, statystyki GUS BDL, akty prawne i dane Sejmu, liczby rejestracji pojazdów, walidacja numerów |

Biblioteki działają na .NET 10 oraz .NET Framework / starszych .NET (netstandard2.0) — także w dodatkach do systemów ERP.

**JSON z generatorem źródeł.** Modele KRS korzystają z publicznych konwerterów z `PolishOpenData.Krs.Serialization` (`KrsDateJsonConverter`, `KrsTimestampJsonConverter`), więc na .NET 8 lub nowszym można dodać `KrsCurrentExtract` albo `KrsFullExtract` do własnego `JsonSerializerContext` (np. do przechowywania odpisów) bez rejestrowania konwerterów. Jeśli parsujesz surowe odpowiedzi API KRS samodzielnie, zamiast wywoływać `IKrsClient`, pamiętaj o dwóch rzeczach: odpis jest opakowany w obiekt `odpis`, więc deserializuj ten wewnętrzny obiekt; a nazwy pól rejestru (np. `dataRejestracjiWKRS`) pasują do właściwości tylko bez rozróżniania wielkości liter, więc użyj `JsonSerializerDefaults.Web` — atrybutu `[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]` na kontekście albo `new JsonSerializerOptions(JsonSerializerDefaults.Web)` z serializacją opartą na refleksji na .NET Framework. W przeciwnym razie właściwości pozostaną `null` bez żadnego błędu.

## Walidacja offline

Bez sieci i bez DI:

```bash
dotnet add package PolishOpenData.Core
```

```csharp
using PolishOpenData;

Console.WriteLine(Nip.TryParse("774-000-14-54", out var nip) ? $"Poprawny NIP {nip}" : "Niepoprawny NIP"); // Poprawny NIP 7740001454
Console.WriteLine(KwNumber.TryParse("WA1M/00012345/1", out var kw) ? kw.Court?.Name : "Niepoprawny numer KW"); // Sąd Rejonowy dla Warszawy-Mokotowa …
Console.WriteLine(string.Join(", ", KwNumber.SuggestCorrections("WAIM/00012345/1"))); // WA1M/00012345/1
```

## Szybki start

```bash
dotnet add package PolishOpenData.BialaLista
dotnet add package Microsoft.Extensions.Http.Resilience
```

```csharp
using Microsoft.Extensions.DependencyInjection;
using PolishOpenData;
using PolishOpenData.BialaLista;
using System.Threading.Tasks;

var services = new ServiceCollection();
services.AddBialaListaClient(o => o.TrackQuota = true)
    .AddStandardResilienceHandler(o => o.Retry.ShouldHandle = _ => new ValueTask<bool>(false));
using var provider = services.BuildServiceProvider();
var vat = provider.GetRequiredService<IBialaListaClient>();

var check = await vat.CheckBankAccountAsync(Nip.Parse("774-000-14-54"), Nrb.Parse("06 1600 1127 1843 9838 2000 0034"));
Console.WriteLine(check.Value ? "Rachunek jest na Białej liście" : "Rachunku NIE ma na Białej liście");
Console.WriteLine("Identyfikator zapytania: " + check.RequestId);
```

**Zachowaj `RequestId`.** Każdy `BialaListaResult` zawiera identyfikator i czas zapytania zwrócone przez Białą Listę (`RequestId`, `RequestDateTime`); przechowuj je razem z dokumentacją płatności, aby móc wykazać, kiedy sprawdzono wykaz i jaka była odpowiedź.

Ponawianie zapytań (retry) jest wyłączone dla Białej Listy: każda próba ponowienia to kolejne zapytanie, którego nie liczy powyższy strażnik limitu, a po wyczerpaniu dziennego limitu Biała Lista blokuje cały adres IP (nie tylko ten proces) do północy. Zarejestruj `AddBialaListaClient` raz na proces i współdziel powstałego klienta (albo jeden wspólny `BialaListaQuotaTracker`) — klient utworzony bez DI i bez współdzielonego licznika dostaje własny, prywatny licznik, który nie widzi zapytań innych instancji.

## Szybki start: GUS REGON

`PolishOpenData.Regon` to klient usługi BIR1.2 w GUS: wyszukiwanie po NIP, REGON lub numerze KRS, zapytania zbiorcze po 20 identyfikatorów oraz pełne raporty osób prawnych, przedsiębiorców jednoosobowych i jednostek lokalnych. Wymaga własnego klucza (bezpłatnego: napisz na `regon_bir@stat.gov.pl`); publiczne środowisko testowe GUS działa bez klucza, ale udostępnia starą, zanonimizowaną kopię rejestru.

```bash
dotnet add package PolishOpenData.Regon
```

```csharp
using Microsoft.Extensions.DependencyInjection;
using PolishOpenData;
using PolishOpenData.Bir;
using System.Linq;

var services = new ServiceCollection();
services.AddRegonClient(o => o.UserKey = Environment.GetEnvironmentVariable("MOJA_APLIKACJA_KLUCZ_REGON")); // klucz z własnej konfiguracji
// Publiczne środowisko testowe GUS nie wymaga klucza: services.AddRegonClient(o => o.Environment = RegonEnvironment.Test);
using var provider = services.BuildServiceProvider();
var regon = provider.GetRequiredService<IRegonClient>();

var found = await regon.FindByNipAsync(Nip.Parse("526-104-08-28"));
var entity = found.Value[0];
Console.WriteLine($"{entity.Name}, {entity.Address.City} (REGON {entity.Regon})");

var details = (await regon.GetDetailsAsync(entity, RegonInclude.Pkd)).Value[0];
Console.WriteLine($"{details.LegalFormName}; główne PKD {details.Pkd!.First(p => p.IsPrimary).Code}");
Console.WriteLine($"Źródło: GUS REGON ({found.Environment}), pobrano {found.RetrievedAt:u}");

await regon.LogoutAsync();
```

Domyślnie klient ogranicza się do najostrzejszego okna GUS (3 wywołania na sekundę, 120 na minutę, 6000 na godzinę; zapytanie zbiorcze do 20 identyfikatorów to jedno wywołanie dla limitu na sekundę, a limity na minutę i na godzinę liczą zapytania i identyfikatory: każdy identyfikator wyszukiwania liczy się jako jeden, tak samo jak każde inne zapytanie — logowanie, raport, `GetDataDateAsync`, wylogowanie) i utrzymuje jedną sesję logowania. Metoda zbiorcza sprawdza całą partię przed pierwszym zapytaniem i rzuca `QuotaExceededException` bez wysyłania czegokolwiek, gdy partia nie mieści się w tym, co zostało z okna minutowego lub godzinowego: przy domyślnym oknie jedno wywołanie obejmuje najwyżej 119 różnych identyfikatorów (120, gdy sesja jest już zalogowana, mniej, gdy inne wywołania wykorzystały ostatnią minutę). Nie jest potwierdzone, czy GUS wlicza każdy identyfikator zapytania zbiorczego do swojego limitu na sekundę; jeśli wysyłasz wiele zapytań zbiorczych, używaj mniejszych albo rozłóż je w czasie. Zarejestruj `AddRegonClient` raz na proces i współdziel klienta: GUS liczy zapytania na instancję aplikacji, a sesja działa tylko z adresu IP, który ją utworzył. Wywołaj `LogoutAsync`, gdy proces się kończy; klient nigdy nie robi tego sam. Klient utworzony bez DI dostaje własną, prywatną sesję i własny ogranicznik.

Ponawianie zapytań (retry) jest wyłączone także dla REGON, tak jak dla Białej Listy: ponowienie wykonane przez handler odporności to kolejne zapytanie do GUS, którego ogranicznik nie policzy, a błąd SOAP (Fault), który oznacza, że zapytanie było błędne, przychodzi jako HTTP 500 i też zostałby ponowiony. Jeśli dodajesz `AddStandardResilienceHandler`, wyłącz w nim ponowienia, jak w przykładzie z Białą Listą.

**Klucze i środowisko testowe.** Biblioteka działa w modelu „przynieś własny klucz”: nie zawiera produkcyjnego klucza, nigdy nie czyta zmiennych środowiskowych i nigdy nie zapisuje ani nie wypisuje Twojego klucza. Instrukcja techniczna GUS (rozdział 3.6.3) uznaje za niedopuszczalne, by oprogramowanie wymuszało na każdym użytkowniku końcowym osobny wniosek o klucz, ale GUS poinformował autora 2026-10-15, że w tym projekcie każdy użytkownik końcowy może wystąpić o własny klucz i z niego korzystać; ta odpowiedź dotyczy tego projektu, więc zanim zaczniesz rozpowszechniać własną aplikację opartą na bibliotece, sprawdź zasady GUS. `RegonEnvironment.Test` wybiera publiczną usługę testową GUS i jej opublikowany klucz testowy (skonfigurowany `UserKey` jest tam pomijany i nigdy nie trafia do usługi testowej, więc możesz zostawić własny klucz w konfiguracji i tylko przełączyć środowisko); każdy wynik podaje środowisko, z którego pochodzi (`RegonResult.Environment`), więc zanonimizowane dane testowe (głównie z 2014 r.) nie wyglądają na aktualne.

**Koszt.** Szczegóły kosztują zapytania: osoba prawna to logowanie, wyszukanie i jeden raport (3 zapytania), każda opcjonalna lista (`RegonInclude.Pkd`, `LocalUnits`, `Partners`) to kolejne zapytanie, a przedsiębiorca jednoosobowy potrzebuje raportu ogólnego oraz jednego raportu na rodzaj działalności. `RegonResult.DataAsOf` jest wypełnione dopiero po wywołaniu `GetDataDateAsync` (jedno zapytanie).

**Raporty zbiorcze.** Aby odświeżać rekordy, które już masz, zapytaj GUS, co zmieniło się wczoraj, zamiast wyszukiwać wszystko od nowa (`IRegonSummaryReports`, z tego samego kontenera):

```csharp
var summaries = provider.GetRequiredService<IRegonSummaryReports>();
var yesterday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Warsaw")).AddDays(-1); // GUS liczy dni według czasu polskiego; w .NET Framework użyj identyfikatora Windows "Central European Standard Time", a minimalne kontenery nie mają danych stref czasowych
var changed = await summaries.GetSummaryReportAsync(yesterday, RegonSummaryReport.AktualizowanePodmiotyPrawneOrazDzialalnosciOsFizycznych);
var mine = new HashSet<Regon>(myRegons);                           // numery REGON, które już masz
foreach (var r in changed.Value.Where(mine.Contains))
{
    var fresh = await regon.FindByRegonAsync(r);                   // pobierz ponownie tylko pasujące
}
```

GUS udostępnia tylko ostatnie 7 dni, więc po awarii sprawdź ponownie całą swoją listę. Nie pytaj o wczorajszy dzień tuż po północy: GUS mógł jeszcze nie przygotować raportu, a pusta lista lub błąd 102 mogą oznaczać „jeszcze niegotowe”; okno obejmuje 7 dni, więc zapytaj ponownie później rano albo zapytaj też jeszcze raz o dzień wcześniejszy. Lista jest pusta, gdy GUS nie ma danych za dany dzień, a wywołanie kosztuje jedno zapytanie (oraz logowanie, gdy nie ma sesji albo odpowiedź była pusta). Zanim z tego skorzystasz, przeczytaj „Odpowiedzialne korzystanie” niżej. Serwer MCP celowo nie ma narzędzia do raportów zbiorczych.

## Jednoosobowe działalności: rejestr CEIDG

`PolishOpenData.Ceidg` czyta CEIDG (Centralną Ewidencję i Informację o Działalności Gospodarczej) przez API v3 Ministerstwa: wpisy właściciela po NIP lub REGON albo jeden wpis po identyfikatorze, ze statusem, datami rozpoczęcia, zawieszenia i zakończenia, adresem i kodami PKD. Wymaga własnego, bezpłatnego tokenu z biznes.gov.pl (e-usługa 00_9999_00, wymaga logowania Profilem Zaufanym). Token jest osobisty: trzymaj go na serwerze, nigdy w przeglądarce (API i tak nie wysyła nagłówków CORS).

```csharp
services.AddCeidgClient(o => o.Token = Environment.GetEnvironmentVariable("MY_APP_CEIDG_TOKEN")); // Twój token, z własnej konfiguracji
var ceidg = provider.GetRequiredService<ICeidgClient>();
foreach (var firma in await ceidg.FindByNipAsync(Nip.Parse("5260250995")))   // pusta lista: brak w CEIDG (spółki są w KRS)
{
    Console.WriteLine($"{firma.Name}: {firma.Status}, od {firma.StartDate}");
}
```

Jedna osoba może mieć kilka wpisów (zakończony i działający), więc wyszukiwanie zwraca listy. CEIDG pozwala na 1000 zapytań na 60 minut na token; klient sam się nie ogranicza i niczego nie ponawia (ponowienie to kolejne zapytanie wliczane do limitu). Imiona i nazwiska przedsiębiorców to dane osobowe: używaj ich do identyfikacji firmy, nie do budowania list.

## Statystyka lokalna: GUS Bank Danych Lokalnych

`PolishOpenData.Bdl` czyta Bank Danych Lokalnych GUS (BDL): tysiące wskaźników (ludność, bezrobocie, mieszkania, budżety...) dla każdego województwa, powiatu i gminy, po latach. Klucz nie jest potrzebny; darmowy osobisty klucz z rejestracji w BDL (nagłówek `X-ClientId`) podnosi limity.

```csharp
services.AddBdlClient();   // opcjonalnie: o => o.ClientId = "twój-własny-klucz"
var bdl = provider.GetRequiredService<IBdlClient>();
var gmina = (await bdl.SearchUnitsAsync("Kraków", BdlLevel.Gmina)).Items.Single();   // ta sama nazwa pasuje też do powiatu i podregionu: wybierz poziom
var data = await bdl.GetDataByUnitAsync(gmina.Id, [72305], [2025]);            // zmienna 72305: ludność ogółem
foreach (var value in data.Series[0].Values)
{
    Console.WriteLine($"{value.Year}: {value.Value?.ToString() ?? "brak danych"}");
}
```

Nazwy zmiennych same w sobie mówią niewiele („ogółem, ogółem”): `GetSubjectAsync` zwraca temat, który je wyjaśnia. Komórka może mieć zero-zapychacz, które GUS oznacza jako tajemnicę statystyczną, brak lub dane jeszcze niedostępne; biblioteka zamienia je na `Value == null` i zachowuje znacznik GUS w `Flag`. Nieistniejący identyfikator nie jest błędem: zapytania o dane zwracają pusty wynik. Limity anonimowe to 5 zapytań na sekundę, 100 na 15 minut, 1000 na 12 godzin i 10 000 na tydzień (błędny `ClientId` nie jest odrzucany, po cichu dostajesz limity anonimowe); klient sam się nie ogranicza i niczego nie ponawia, a `GetDataByVariableAsync` zużywa jedno zapytanie na 100 jednostek (wszystkie gminy w Polsce to około 25). Dane mają licencję CC BY 4.0: podawaj „Główny Urząd Statystyczny, Bank Danych Lokalnych”. Kod TERYT w `BdlUnit.Teryt` jest wyliczany z identyfikatora jednostki, czego GUS nie dokumentuje.

## Rejestracje pojazdów: CEPiK

`PolishOpenData.Cepik` czyta publiczne API pojazdów CEPiK (Centralna Ewidencja Pojazdów i Kierowców, `api.cepik.gov.pl`): liczy pojazdy w województwie lub w całym kraju dla wybranego okresu, czyta strony z pojazdami i ich danymi technicznymi oraz słowniki dopuszczalnych wartości. Klucz nie jest potrzebny.

```bash
dotnet add package PolishOpenData.Cepik
```

```csharp
services.AddCepikClient();
var cepik = provider.GetRequiredService<ICepikClient>();
var electricCars = await cepik.CountVehiclesAsync(
    new CepikVehicleQuery(CepikVoivodeship.Opolskie, new DateOnly(2026, 11, 1))
    {
        To = new DateOnly(2026, 11, 30),
        VehicleType = "SAMOCHÓD OSOBOWY",
        Fuel = "ENERGIA ELEKTRYCZNA",
    });
Console.WriteLine($"Samochody elektryczne: {electricCars.Count}");
```

- **Co jest liczone.** Liczone są pojazdy zarejestrowane dziś (chyba że onlyRegistered to false) w województwie, w którym są zarejestrowane teraz, według daty pierwszej rejestracji w Polsce (albo ostatniej, przy dateType last). W bibliotece to właściwości `OnlyRegistered` i `DateType` w `CepikVehicleQuery`.
- **Najwyżej 2 lata w jednym zapytaniu.** Dłuższy okres podziel.
- **Bywa wolno lub niedostępnie.** CEPiK potrafi odpowiadać wolno albo przez chwilę nie odpowiadać; klient ponawia zapytania, a gdy to nie pomaga, rzuca wyjątek, który to mówi. Ma własne ponowienia i limity czasu, więc nie dodawaj kolejnych do klienta HTTP. Wysyła jedno zapytanie naraz.
- **Cały kraj.** `CountVehiclesInAllVoivodeshipsAsync` wysyła co najmniej 17 zapytań i może trwać kilka minut.
- **Dokładne wartości.** CEPiK odrzuca nieznaną markę, paliwo, rodzaj pojazdu lub pochodzenie (np. literówkę w nazwie marki); dopuszczalne wartości zwraca `GetDictionaryAsync`. Nieznany model nie jest odrzucany, po prostu nic do niego nie pasuje.
- **Źródło i licencja.** Podawaj źródło: „Source: Ministerstwo Cyfryzacji, Centralna Ewidencja Pojazdów i Kierowców (api.cepik.gov.pl)”. dane.gov.pl podaje dla tego zbioru CC BY 4.0, ale samo API mówi „brak”, więc oznaczenie licencji jest niejasne; dane są udostępniane do ponownego wykorzystywania na podstawie art. 80ce Prawa o ruchu drogowym i ustawy o otwartych danych.

## Akty prawne: ELI Sejmu

`PolishOpenData.Eli` czyta API ELI Sejmu (`api.sejm.gov.pl/eli`): wyszukuje akty w Dzienniku Ustaw i Monitorze Polskim, podaje status aktu, jego teksty jednolite i akty zmieniające, a pojedynczy artykuł zwraca jako zwykły tekst. Klucz nie jest potrzebny.

```csharp
services.AddEliClient();
var eli = provider.GetRequiredService<IEliClient>();
var kc = EliActId.Parse("Dz.U. 1964 poz. 93");                      // także DU/1964/93 albo WDU19640160093
var current = await eli.GetCurrentTextAsync(kc);                     // najnowszy tekst jednolity, najnowszy z HTML, co się zmieniło potem
var article = await eli.GetArticleAsync(current.NewestWithHtml!.Id, "415");
Console.WriteLine($"{article?.Text}\n(z {current.NewestWithHtml.DisplayAddress}; aktualny: {current.IsHtmlTextCurrent})");
```

**Tekst może być starszy niż obowiązujące prawo.** API udostępnia HTML i strukturę tylko dla aktów do 2024 roku: wszystkie akty od 2025, także teksty jednolite, mają tylko PDF (w listopadzie 2026 najnowszy tekst jednolity Kodeksu cywilnego to Dz.U. 2026 poz. 795, tylko PDF, a najnowszy z tekstem pochodzi z 2024). Dlatego `GetArticleAsync` czyta dokładnie ten akt, który podasz, i nie twierdzi, że jest aktualny: przed zacytowaniem sprawdź `GetCurrentTextAsync` i pola `IsHtmlTextCurrent`, `NewestConsolidated` oraz zmiany od tamtego tekstu. HTML aktu podstawowego to jego pierwotny tekst (dla Kodeksu cywilnego z 1964 roku) i jest oferowany tylko wtedy, gdy akt nie ma tekstu jednolitego. Dla aktu bez HTML dostajesz metadane i odnośnik do PDF; biblioteka nie czyta PDF-ów. Uchylony akt albo tekst, który nie obowiązuje, nigdy nie jest uznawany za aktualny (`BaseActInForce`, `BaseActStatus`). Rozporządzenia czytasz po paragrafach: `GetArticleAsync(id, "§ 2")`.

API nie publikuje limitów; klient niczego nie ponawia. Artykuł kosztuje dwa zapytania (struktura, zapamiętywana w obrębie jednej instancji klienta dla ostatnich 16 aktów, i tekst), sprawdzenie aktualności jedno plus do pięciu. Akty prawne są jawne (nie podlegają prawu autorskiemu); podawaj źródło: Sejm RP, API ELI.

## Parlament: API Sejmu

`PolishOpenData.Sejm` czyta API Sejmu (`api.sejm.gov.pl/sejm`): procesy legislacyjne i druki (z aktem, który z nich powstał), głosowania z wynikiem klubów, kluby i komisje. Klucz nie jest potrzebny.

```csharp
services.AddSejmClient();
var sejm = provider.GetRequiredService<ISejmClient>();
var term = await sejm.GetCurrentTermAsync();
var voting = await sejm.GetVotingAsync(term.Number, sitting: 67, number: 1);       // wyniki klubów, bez nazwisk
foreach (var club in voting!.Clubs) Console.WriteLine($"{club.Club}: za {club.Yes}, przeciw {club.No}, wstrzymało się {club.Abstain}");
var process = await sejm.GetProcessAsync(term.Number, "318");                      // etapy i powstały akt
Console.WriteLine(process?.Summary.Eli);                                           // DU/2024/878: przekaż klientowi ELI
```

**Domyślnie poziom klubów.** API podaje głos każdego posła z nazwiska. Klient sumuje je do wyników klubów, a głosy indywidualne zwraca tylko po `includeMpVotes: true` (jedno głosowanie na wywołanie); składy klubów i komisji tylko po `includeMembers: true`. Używaj głosów indywidualnych tylko do zadanego pytania: nie składaj rejestru głosowań konkretnej osoby. **Uchwalenie to jeszcze nie ustawa.** Proces uchwalony przez Sejm ma `Eli` tylko wtedy, gdy stał się aktem; wnioski, powołania i listy kandydatów go nie mają. Przyjęcie lub odrzucenie głosowania nie jest polem urzędowym: porównaj `Yes` z `MajorityVotes` i traktuj to jako wniosek.

API nie publikuje limitów, a klient niczego nie ponawia. Odpowiedź o głosowaniu ma 45 do 90 KB. Klient nie polega na sortowaniu API (14 listopada 2026 ignorowało `sort_by`, dzień później je respektowało): procesy idą rosnąco po numerze, głosowania od najstarszego, a wyszukiwanie głosowań nie podaje sumy (`HasMore` jest dokładne, bo prosimy o jeden element więcej). Podawaj źródło: Sejm RP, API Sejmu.

## Sprawdzanie Białej Listy offline

Ministerstwo Finansów publikuje Białą Listę codziennie jako plik płaski (skróty par NIP i rachunek). `PolishOpenData.BialaLista.Offline` pobiera plik na wybrany dzień, raz buduje lokalny indeks, a potem odpowiada na dowolną liczbę zapytań z dysku: bez limitu zapytań, a sprawdzane pary NIP/rachunek nie opuszczają Twojego komputera. Używaj go do dużych partii (przelewy zbiorcze, import do ERP); gdy potrzebujesz identyfikatora zapytania jako dowodu, użyj `PolishOpenData.BialaLista`.

```bash
dotnet add package PolishOpenData.BialaLista.Offline
```

```csharp
using Microsoft.Extensions.DependencyInjection;
using PolishOpenData;
using PolishOpenData.BialaLista.Offline;

var services = new ServiceCollection();
services.AddVatWhitelistOffline(o => o.DatesToKeep = 3);
using var provider = services.BuildServiceProvider();
var offline = provider.GetRequiredService<IVatWhitelistOffline>();

await offline.PrepareAsync(); // opcjonalnie: pobiera i indeksuje dzisiejszy plik teraz, a nie przy pierwszym sprawdzeniu
var checks = await offline.CheckManyAsync(new[]
{
    (Nip.Parse("774-000-14-54"), Nrb.Parse("06 1600 1127 1843 9838 2000 0034")),
});
foreach (var c in checks)
    Console.WriteLine($"{c.Nip}: {c.Status} (plik z {c.FileDate:yyyy-MM-dd}, wygenerowany {c.GeneratedOn:yyyy-MM-dd})");
```

- **Trzy odpowiedzi.** `Active`, `Exempt` albo `NotFound`. `NotFound` oznacza „nie znaleziono w pliku” (sprawdzono zwykły skrót i każdą maskę rachunku wirtualnego banku danego rachunku), a nie dowód, że rachunku nie ma na Białej Liście; `MatchedVirtualAccountMask` mówi, że parę znaleziono przez maskę.
- **Pierwsze użycie daty jest wolne.** Pobiera się ok. 250 MB i buduje indeks. Przy szybkim łączu trwało to ok. 4 minut (październik 2026), a gdy serwer MF jest wolny, co zdarza się w godzinach pracy, znacznie dłużej. Pobrany plik jest usuwany po zbudowaniu indeksu. Wywołaj `PrepareAsync` z wyprzedzeniem, aby uniknąć czekania: MF publikuje plik na dzień D około 23:00 w dniu D−1, więc dobry moment to wieczór poprzedniego dnia. `PrepareAsync` przyjmuje `IProgress<VatWhitelistPreparationProgress>` i `CancellationToken`. Klient HTTP zarejestrowany przez `AddVatWhitelistOffline` nie ma limitu czasu; przerywaj tokenem.
- **Katalog danych i zajętość dysku.** Gotowe indeksy trafiają do `PolishOpenData/BialaListaOffline` w lokalnym folderze danych aplikacji użytkownika; inny folder ustawisz w `VatWhitelistOfflineOptions.DataDirectory`. Indeks zajmuje ok. 60 MB na datę (3,7 mln wpisów w październiku 2026). `DatesToKeep` (domyślnie 5) to liczba ostatnio używanych dat zachowywanych na dysku.
- **Tylko jeden komputer.** Użyj folderu na lokalnym dysku; udział sieciowy nie jest obsługiwany. Procesy na tym samym komputerze, które współdzielą folder, współdzielą gotowe indeksy; gdy jeden proces przygotowuje datę, drugi, który potrzebuje tej samej daty, czeka do `LockTimeout` (domyślnie 15 minut), a potem rzuca `TimeoutException`.
- **Daty.** Od 30 dni wstecz do jutra (czas warszawski), domyślnie dziś. Dla daty zawsze zwracana jest odpowiedź z pliku z tej daty. Poza oknem, gdy plik nie został jeszcze opublikowany, nie da się go pobrać albo nie przejdzie weryfikacji, wywołanie rzuca `VatWhitelistDataUnavailableException` (zob. `Reason`), zamiast odpowiadać danymi z innego dnia.
- **Bez identyfikatora zapytania, bez dowodu.** Plik płaski nie daje identyfikatora zapytania. Gdy potrzebujesz dowodu dla urzędu skarbowego, sprawdź przez klienta REST (`PolishOpenData.BialaLista`) i zachowaj `RequestId`.
- **Czas sprawdzenia i czas danych.** `FileDate` i `GeneratedOn` opisują dane; czas samego sprawdzenia zapisz we własnym zakresie.

## Działki i geokodowanie

`PolishOpenData.Uldk` wyszukuje działki ewidencyjne w usłudze ULDK GUGiK, a `PolishOpenData.Uug` zamienia adres na współrzędne za pomocą geokodera GUGiK; oba klienty korzystają ze wspólnych typów współrzędnych z `PolishOpenData.Geo.Core`. Obie usługi są publiczne i nie wymagają klucza.

```bash
dotnet add package PolishOpenData.Uldk
dotnet add package PolishOpenData.Uug
```

```csharp
using Microsoft.Extensions.DependencyInjection;
using PolishOpenData.Geo;
using PolishOpenData.Uldk;
using PolishOpenData.Uug;

var services = new ServiceCollection();
services.AddUldkClient();
services.AddUugClient();
using var provider = services.BuildServiceProvider();
var uug = provider.GetRequiredService<IUugClient>();
var uldk = provider.GetRequiredService<IUldkClient>();

// Adres -> współrzędne -> działka. Punktem jest tylko dopasowanie typu Address; niepełny adres daje dopasowanie Street lub City.
var matches = await uug.GeocodeAsync("Warszawa, Krucza 50");
if (matches is [{ Kind: UugMatchKind.Address } match])
{
    var parcel = await uldk.GetParcelAtAsync(match.Location, ParcelGeometryKind.Wgs84);
    Console.WriteLine($"{parcel?.Id}, {parcel?.CommuneName}");   // null: w tym punkcie nie ma działki
    Console.WriteLine(parcel?.Geometry?.Wkt);                    // POLYGON((długość szerokość, ...)), EPSG:4326
}

// Po identyfikatorze albo po nazwie obrębu i numerze („Krzewina 134” może pasować do kilku działek, więc bez geometrii).
var byId = await uldk.GetParcelByIdAsync(ParcelId.Parse("146510_8.0507.41/1"));
var byName = await uldk.FindParcelsAsync("Krzewina 134");
```

- **Kolejność osi.** Żadna pozycja nie jest gołą parą liczb: `Wgs84Point(Latitude, Longitude)` i `Pl1992Point(Easting, Northing)` nazywają swoje osie, a składowych `X`/`Y` nie ma. W `Wgs84Point` najpierw podaje się szerokość geograficzną (Warszawa to ok. 52,2; 21,0), natomiast WKT, także geometria zwracana przez bibliotekę, zapisuje najpierw długość. Zamieniona para WGS-84 jest odrzucana wyjątkiem `ArgumentOutOfRangeException` przed wysłaniem jakiegokolwiek zapytania, bo zakresy dla Polski (szerokość 48,9–55,0, długość 14,0–24,2) nie nakładają się.
- **Brak wyniku to nie błąd.** Działka, która nie istnieje, to `null`, a wyszukiwanie bez trafień to pusta lista. Odpowiedź będąca stroną HTML (zapora GUGiK) rzuca `PolishOpenDataApiException` z `ErrorCode = "blocked"`.
- **Co zawiera działka.** Identyfikator, numer, obręb, gminę, powiat, województwo, prostokąt otaczający w PL-1992 (`Extent`) oraz na życzenie granicę w WKT w PL-1992 lub WGS-84 (`ParcelGeometryKind`; WGS-84 kosztuje jedno dodatkowe zapytanie). ULDK nie podaje powierzchni.
- **Punkt adresowy to nie cała nieruchomość.** Oznacza wejście do budynku, więc znaleziona w nim działka to ta pod tym wejściem, niekoniecznie cała nieruchomość.
- **Obliczenia na geometrii.** `PolishOpenData.Geo.Nts` (opcjonalny, zależy od NetTopologySuite, działa w Native AOT) zamienia granicę na geometrię NetTopologySuite: `var pole = parcel.Geometry!.ToNtsGeometry().Area;` daje metry kwadratowe dla `ParcelGeometryKind.Pl1992` i stopnie kwadratowe (bezużyteczne) dla WGS-84. `Pl1992Point.ToNtsPoint()` i `Wgs84Point.ToNtsPoint()` dają punkty w tym samym układzie.
- **Ponowienia i równoległość.** Biblioteki nigdy nie ponawiają zapytań. Klient zarejestrowany przez `AddUldkClient` lub `AddUugClient` otwiera najwyżej 4 połączenia na usługę. Jeśli chcesz ponowień, dodaj `.AddStandardResilienceHandler()` (z pakietu `Microsoft.Extensions.Http.Resilience`) do zwróconego buildera i ustaw ich niewiele.

## Ceny nieruchomości

`PolishOpenData.Rcn` czyta transakcje nieruchomościami z Rejestru Cen Nieruchomości (RCN) GUGiK przez jego publiczną usługę WFS: lokale (mieszkania, garaże, lokale usługowe), działki i budynki, z ceną, datą i miejscem. Korzysta z typów współrzędnych z `PolishOpenData.Geo.Core` i nie wymaga klucza.

```bash
dotnet add package PolishOpenData.Rcn
```

```csharp
using Microsoft.Extensions.DependencyInjection;
using PolishOpenData.Geo;
using PolishOpenData.Rcn;

var services = new ServiceCollection();
services.AddRcnClient();
using var provider = services.BuildServiceProvider();
var rcn = provider.GetRequiredService<IRcnClient>();

// Mieszkania sprzedane w 2025 r. w kwadracie o boku 300 m w centrum Warszawy (PL-1992: Easting, Northing).
var transactions = await rcn.GetTransactionsAsync(new RcnQuery
{
    Area = new Pl1992Bbox(new Pl1992Point(637800, 486300), new Pl1992Point(638100, 486600)),
    From = new DateOnly(2025, 1, 1),
    To = new DateOnly(2025, 12, 31),
    PremisesFunction = RcnPremisesFunction.Residential,
});
var summary = transactions.Summarize();   // rzuca InvalidOperationException, gdy transactions.Truncated
Console.WriteLine($"{summary.Count} sprzedaży, mediana {summary.Median:N0} zł/m², najnowsza {summary.Newest}");
```

- **Tylko zapytania z ograniczeniem.** `RcnQuery` wymaga obszaru (`Area`, najwyżej 25 km²) albo czterocyfrowego kodu powiatu (`PowiatCode`; `1465` to Warszawa). Usługa nie ma filtra gminy: dla obszaru mniejszego niż powiat użyj `Area`. `MaxRecords` domyślnie wynosi 1000 (od 1 do 5000). Gdy wierszy jest więcej, `Truncated` ma wartość `true`, nic nie jest po cichu pomijane, a `Summarize()` rzuca wyjątek: zawęź obszar, okres lub filtry. Klient wysyła jedno zapytanie z limitem `count` na stronę liczącą 500 wierszy.
- **Cena za m² pochodzi z wiersza lokalu.** `RcnTransaction.PricePerSquareMetre` to cena lokalu podzielona przez jego powierzchnię użytkową. Nigdy nie jest liczona z `TotalPrice`, czyli ceny całej transakcji, która powtarza się w każdym wierszu aktu obejmującego kilka lokali, działek lub budynków. Ma wartość `null`, gdy brakuje ceny lub powierzchni, nie są liczbami albo nie są dodatnie. Garaże i lokale usługowe są w tej samej warstwie co mieszkania, więc filtruj przez `PremisesFunction` (narzędzie MCP domyślnie wybiera mieszkania).
- **`Summarize()` liczy próbę cen rynkowych.** Bierze sprzedaże lokali, które mają cenę za m², bez udziału ułamkowego (`1/1` albo brak), z wolnego rynku lub bez podanego rodzaju sprzedaży, oraz własność lokalu wraz z prawem związanym (albo bez podanego prawa). Zwraca medianę, kwartyle (interpolacja liniowa) i liczbę wierszy odrzuconych z każdego powodu; mniej niż 5 sprzedaży oznacza `SmallSample`.
- **`RcnPriceStatistics.Classify` mówi, dlaczego sprzedaż nie wchodzi do statystyk.** Dla wiersza lokalu zwraca `RcnExclusionReason` (`None`, gdy wiersz jest liczony); `Summarize()` stosuje tę samą regułę.
- **Dane są opóźnione o miesiące.** 15 października 2026 r. najnowsza transakcja w powiecie 1465 miała datę 28 maja 2026 r. Sprawdź `Newest`, zanim podasz liczbę jako aktualną.
- **Pozycja i pola.** `Location` to `Pl1992Point`, środek obwiedni obiektu (biblioteka nie czyta geometrii wielokątów). Właściwości typowane obejmują to, co ma znaczenie dla warstwy (data, rynek, liczba izb, piętro, powierzchnia użytkowa, identyfikatory działki i budynku, adres); `Fields` zawiera każde opublikowane pole jako tekst, także imię i nazwisko notariusza oraz numer aktu. Cena, powierzchnia, piętro lub liczba izb, która jest pusta albo nie jest liczbą, ma wartość `null` (dotyczy to także `TotalPrice`), a opublikowany tekst zostaje w `Fields`; wiersz bez daty, identyfikatora lub obwiedni jest błędem. Klient nigdy nie ponawia zapytań, a zarejestrowany przez `AddRcnClient` otwiera najwyżej 4 połączenia. Usługa zgłasza błędy jako HTTP 400 z raportem wyjątku OGC, który klient rzuca jako `PolishOpenDataApiException`.

## Demo online

[Demo online](https://jaceksmi.github.io/PolishOpenData/) pokazuje pakiety `PolishOpenData.Uldk`, `PolishOpenData.Uug` i `PolishOpenData.Rcn` na mapie: wpisz adres albo kliknij miejsce, aby zobaczyć działkę ewidencyjną i ceny, za jakie w pobliżu sprzedano mieszkania. Strona działa w całości w przeglądarce, łączy się bezpośrednio z usługami GUGiK i sama niczego nie zapisuje (usługi GUGiK mogą ustawiać własne pliki cookie); jest nieoficjalna, dane RCN są opóźnione o miesiące, a podane liczby mają charakter informacyjny i nie stanowią wyceny. Kod źródłowy: [`demo/PolishOpenData.Demo`](demo/PolishOpenData.Demo).

## Serwer MCP

Wymaga [.NET 10 SDK](https://dotnet.microsoft.com/download). Bez kluczy API; opcjonalne narzędzie REGON wymaga Twojego własnego, bezpłatnego klucza GUS (niżej). Narzędzia do działek, geokodowania i cen nieruchomości wysyłają wszystkie zapytania do GUGiK i ponawiają jedno nieudane zapytanie (błąd przejściowy) raz.

```bash
claude mcp add --transport stdio --scope user polish-open-data -- dotnet dnx PolishOpenData.Mcp --yes
```

Konfiguracje dla VS Code, Claude Desktop i Cursor: zob. [README.md](https://github.com/JacekSmi/PolishOpenData/blob/main/README.md#mcp-server-for-ai-assistants).

**Opcjonalnie: narzędzie REGON.** `lookup_regon` pojawia się tylko wtedy, gdy serwer znajdzie Twój własny, bezpłatny klucz GUS w zmiennej środowiskowej `POLISHOPENDATA_REGON_KEY`; bez niej serwer nie ma narzędzia REGON i niczego nie wysyła do GUS. Klucz uzyskasz od GUS (`regon_bir@stat.gov.pl`); zostaje na Twoim komputerze i trafia wyłącznie do GUS. Dodaj go w bloku `env` konfiguracji serwera (przykład w [README.md](https://github.com/JacekSmi/PolishOpenData/blob/main/README.md#mcp-server-for-ai-assistants)); w Claude Code służy do tego `claude mcp add --env`, w VS Code blok `env` w `.vscode/mcp.json`. Narzędzie zwraca dla każdego pasującego wpisu typ, nazwę, REGON, NIP i adres, a dla pierwszych pięciu także status (wyliczony z dat GUS), ważne daty, główne PKD oraz, dla osób prawnych, formę prawną i rejestr. Nigdy nie zwraca danych kontaktowych, danych osobowych właścicieli ani list jednostek lokalnych; nazwy to tekst niezaufany. Tylko dane produkcyjne; źródło: GUS BIR1.2 (`sources`).

**Opcjonalnie: narzędzie CEIDG.** `lookup_ceidg` pojawia się tylko wtedy, gdy serwer znajdzie Twój własny token API CEIDG w zmiennej środowiskowej `POLISHOPENDATA_CEIDG_TOKEN`; bez niej serwer nie ma narzędzia CEIDG i nic nie wysyła do CEIDG. Token uzyskasz na biznes.gov.pl (e-usługa 00_9999_00, logowanie Profilem Zaufanym); jest osobisty, zostaje na Twoim komputerze i jest wysyłany tylko do CEIDG. Ustaw go w tym samym bloku `env` co klucz REGON.

**Narzędzia statystyczne (bez klucza).** `find_statistical_unit`, `search_statistics` i `get_statistics` czytają Bank Danych Lokalnych GUS. Działają bez klucza w anonimowych limitach GUS (5 na sekundę, 100 na 15 minut); darmowy osobisty klucz z rejestracji w BDL, ustawiony w `POLISHOPENDATA_BDL_CLIENT_ID`, podnosi je (błędny klucz nie jest odrzucany, po cichu dostajesz limity anonimowe). Dane mają licencję CC BY 4.0: `get_statistics` zwraca `null`, gdy GUS nie ma wartości (tajemnica, brak, jeszcze niedostępne), nigdy zero.

Narzędzia: `find_statistical_unit`, `search_statistics` i `get_statistics` (statystyka lokalna GUS: znajdź jednostkę, wskaźnik i odczytaj wartości po latach), `search_legal_acts`, `get_legal_act` i `get_legal_article` (akty prawne z API ELI Sejmu: wyszukiwanie, status i aktualność tekstu, pojedynczy artykuł lub § rozporządzenia jako tekst ze źródłem; zawsze czytaj `isCurrent` i `warning`, bo API udostępnia HTML tylko do 2024 roku), `lookup_company` (dane firmy po NIP/REGON/KRS), `check_vat_bank_account` (Biała Lista przed zapłatą faktury), `check_vat_bank_account_offline` (to samo z pliku płaskiego MF: bez limitu zapytań, do 50 par naraz, bez identyfikatora zapytania, a sprawdzane pary nie opuszczają komputera; pierwsze wywołanie dla danej daty pobiera ok. 250 MB, co trwa kilka minut, a przy wolnym serwerze MF znacznie dłużej; `not_found` oznacza „nie znaleziono w pliku”; zmienna `POLISHOPENDATA_OFFLINE_DIR` wskazuje lokalny folder danych, nie udział sieciowy), `get_krs_extract` (zarząd, kapitał, PKD), `find_parcel` (działka po identyfikatorze, współrzędnych WGS-84 — najpierw szerokość — adresie albo nazwie obrębu i numerze, np. „Krzewina 134” zwraca wszystkie pasujące działki; wynik to identyfikator, numer, obręb, gmina, powiat, województwo i środek prostokąta otaczającego; `includeGeometry` dodaje pełną granicę w WKT w EPSG:4326, nie dla wyszukiwania po nazwie obrębu; adres daje działkę tylko wtedy, gdy wskazuje dokładnie jeden punkt adresowy — wejście do budynku, niekoniecznie całą nieruchomość — w przeciwnym razie zwracani są kandydaci geokodera; bez powierzchni działki, bo ULDK jej nie podaje; źródła: ULDK, a dla adresu także UUG, w polu `sources`), `geocode_address` (adres na współrzędne WGS-84 z dokładnością dopasowania; każde dopasowanie mówi, czy jest adresem, ulicą czy miejscowością — niepełny adres daje punkt reprezentatywny ulicy lub miejscowości; źródło: UUG, w polu `source`), `property_prices` (za ile sprzedano nieruchomości w okolicy: mediana i kwartyle ceny za m² mieszkań — sprzedaży rynkowych całych lokali, czyli ceny lokalu podzielonej przez jego powierzchnię użytkową — oraz najnowsze pojedyncze transakcje lokalami, działkami lub budynkami, z rejestru RCN przez GUGiK; szukasz dokładnie jednym z: adres — musi wskazywać jeden punkt adresowy, w przeciwnym razie zwracani są kandydaci geokodera — współrzędne WGS-84, najpierw szerokość, albo czterocyfrowy kod powiatu; dla adresu i współrzędnych podajesz promień od 50 do 2500 m, domyślnie 500; domyślny okres to ostatnie 24 miesiące, a domyślna funkcja lokalu to mieszkalna — `premisesFunction` przyjmuje też garage, commercial, other i any; dane są opóźnione o miesiące, więc każda odpowiedź mówi, jak stara jest najnowsza transakcja; gdy pasuje więcej niż 1000 transakcji, narzędzie zwraca błąd z prośbą o zawężenie obszaru, okresu lub filtrów zamiast niepełnej odpowiedzi; transakcja pokazuje datę, cenę, adres, piętro, powierzchnię, rynek, numer aktu oraz kupującego i sprzedającego tylko według rodzaju — osoba fizyczna, firma itd. — notariusz nigdy nie jest pokazywany i nie ma wyszukiwania po osobie; tylko informacyjnie, to nie wycena; źródła: RCN, a dla adresu także UUG, w polu `sources`), `lookup_regon` (opcjonalnie, wymaga Twojego klucza GUS) i `validate_identifier` (walidacja numerów offline).

Narzędzia parlamentarne (bez klucza): `search_sejm_processes`, `get_sejm_process`, `search_sejm_votings`, `get_sejm_voting` i `get_sejm_body` (API Sejmu: procesy legislacyjne ze statusem, osią czasu i aktem ELI, głosowania z wynikiem klubów, kluby i komisje). Głosy podawane są klubami; głos pojedynczego posła i nazwiska członków klubów lub komisji tylko po `includeMpVotes` lub `includeMembers`, jako dane osobowe. Uchwalenie to jeszcze nie ustawa: akt (id ELI dla `get_legal_act`) jest tylko wtedy, gdy powstał. Wynik głosowania (przyjęto lub odrzucono) to wniosek z liczby głosów za, nie pole API. Podawaj źródło: Sejm RP, API Sejmu.

Narzędzia pojazdowe (bez klucza): `count_vehicle_registrations` i `list_vehicle_dictionary` (CEPiK). Liczenie przyjmuje województwo (kod, nazwę albo `all`, wtedy także z sumą dla kraju) i okres najwyżej 2 lat, opcjonalnie z filtrem po marce, paliwie i rodzaju pojazdu. Liczone są pojazdy zarejestrowane dziś (chyba że onlyRegistered to false) w województwie, w którym są zarejestrowane teraz, według daty pierwszej rejestracji w Polsce (albo ostatniej, przy dateType last). CEPiK potrafi odpowiadać wolno albo przez chwilę nie odpowiadać, a `all` to co najmniej 17 zapytań i nawet kilka minut. CEPiK odrzuca nieznaną markę, paliwo lub rodzaj pojazdu: pisownię sprawdzisz przez `list_vehicle_dictionary` (słowniki województw, marek, paliw, rodzajów pojazdów, pochodzenia i sposobów produkcji, najwyżej 50 pozycji naraz z liczbą dopasowań). Podawaj źródło: „Source: Ministerstwo Cyfryzacji, Centralna Ewidencja Pojazdów i Kierowców (api.cepik.gov.pl)”; oznaczenie licencji jest niejasne (zob. [Rejestracje pojazdów](#rejestracje-pojazdów-cepik)).

## Księgi wieczyste

`KwNumber` sprawdza offline numery w formacie `WA1M/00012345/1` na podstawie oficjalnej tabeli kodów (Dz.U. 2026 poz. 740) i podpowiada poprawki typowych literówek. To port logiki walidacji z [pyekw](https://github.com/mhajder/pyekw) autorstwa mhajder (MIT). Biblioteka **nie** łączy się z portalem EKW i celowo nie generuje numerów ksiąg — numer KW jest daną osobową (NSA, III OSK 6508/21).

## Odpowiedzialne korzystanie

- Podawaj źródło danych i czas pobrania. Zawiera je każdy wynik narzędzi MCP korzystających z rejestrów (`lookup_company`, `check_vat_bank_account`, `check_vat_bank_account_offline`, `get_krs_extract`) oraz `BialaListaResult` (w narzędziu offline `Source.RetrievedAt` to czas sprawdzenia, a `fileDate` i `generatedOn` to czas danych); `KrsResult` nie dodaje własnego czasu pobrania — użyj `ToSummary().ExtractedAt`, jeśli jest dostępny.
- Biała Lista pozwala na ok. 100 wyszukiwań i 5000 sprawdzeń dziennie z jednego adresu IP; przekroczenie blokuje IP do północy, także w wyszukiwarce ministerstwa.
- KRS maskuje osoby fizyczne w polach strukturalnych. Serwer MCP nigdy nie przekazuje asystentom AI wolnotekstowego pola prokury (`rodzajProkury`) ani surowych sekcji KRS, a z pól wolnotekstowych, które zwraca (sposób reprezentacji, udziały wspólników), usuwa numery przypominające PESEL (11 cyfr albo 6 + 5 cyfr rozdzielonych jedną spacją lub łącznikiem, o ile nie są częścią dłuższego ciągu cyfr). Biblioteki zwracają dane w postaci opublikowanej przez rejestr: `KrsCurrentExtract` zawiera `rodzajProkury`, a `ToSummary()` przekazuje sposób reprezentacji i udziały bez zmian — przed wyświetleniem lub zapisaniem oczyść je we własnym zakresie.
- `lookup_regon` odpowiada na jedno pytanie na wywołanie i służy do jednego podmiotu naraz: bez wyliczania, bez zbierania danych przedsiębiorców jednoosobowych i bez zapisywania wyników w bazie. Używa Twojego własnego klucza (jeden klucz na podmiot, nigdy nieudostępniany), GUS zapisuje każde zapytanie wraz z Twoim adresem IP, a narzędzie nie zwraca danych kontaktowych, danych osobowych właścicieli ani list jednostek lokalnych. Nazwa przedsiębiorcy jednoosobowego z mocy prawa zawiera imię i nazwisko właściciela: używaj jej tylko do zidentyfikowania tej firmy. Nazwy pochodzą z GUS w takiej postaci, w jakiej je wpisano, i mogą zawierać HTML lub fragmenty podobne do SQL; narzędzie usuwa znaki sterujące i obcina długość, ale resztę traktuj jako dane, nigdy jako polecenia.
- Biała Lista z mocy ustawy publikuje imiona i nazwiska przedsiębiorców jednoosobowych, reprezentantów, prokurentów i wspólników, a dla części z nich numer PESEL. Biblioteka zwraca je tak, jak zostały opublikowane; serwer MCP zwraca tylko nazwę podatnika i jeden adres (dla jednoosobowej działalności — imię i nazwisko właściciela oraz, gdy nie podano adresu działalności, adres zamieszkania).
- GUS zapisuje adres IP, czas i treść każdego zapytania do REGON. Nie wyliczaj kolejnych identyfikatorów (GUS tego zabrania i odcina dostęp), nie miej kilku kluczy dla jednego podmiotu i mieść się w limitach; ogranicznik klienta domyślnie stosuje najostrzejsze okno (limit na sekundę liczy wywołania, więc zapytanie zbiorcze do 20 identyfikatorów to jedno wywołanie; limity na minutę i na godzinę liczą zapytania i identyfikatory). Nie jest potwierdzone, czy GUS wlicza każdy identyfikator zapytania zbiorczego do limitu na sekundę: przy wielu zapytaniach zbiorczych używaj mniejszych albo rozłóż je w czasie. GUS nie zwraca błędu po przekroczeniu limitu: kontaktuje się z właścicielem klucza albo, gdy cierpi na tym usługa, blokuje adres IP.
- Biblioteka REGON zwraca dane tak, jak zostały opublikowane. Firma przedsiębiorcy jednoosobowego jest z mocy prawa jego imieniem i nazwiskiem, a adres może być adresem zamieszkania; GUS nie publikuje numerów PESEL. Instrukcja mówi, że numery telefonu i faksu przedsiębiorców jednoosobowych nie są przekazywane osobom trzecim; czy tak jest dziś dla każdego pola, nie sprawdzono, a w grudniu 2026 r. zmienia się prawo, więc sprawdź, co zapisujesz (`RegonDetails.Fields` zawiera każde pole, które przysłał GUS). Nazwy mogą zawierać HTML lub fragmenty podobne do SQL (GUS przed tym ostrzega): traktuj je jako dane niezaufane.
- Podawaj źródło i czas danych z REGON: `RegonResult` zawiera środowisko (`Production` albo `Test`), czas pobrania oraz, po wywołaniu `GetDataDateAsync`, datę danych. GUS prosi tych, którzy wykorzystują jego dane ponownie, o wskazanie źródła i czasu oraz o informację, że dane zostały przetworzone.
- Raporty zbiorcze REGON (`IRegonSummaryReports`) służą do odświeżania rekordów, które już masz: weź raport „Aktualizowane” lub „Skreslone”, zestaw go z własnym zbiorem numerów REGON i pobierz ponownie tylko pasujące. Listy podmiotów mieszają spółki i przedsiębiorców jednoosobowych (osoby fizyczne), a 9-cyfrowy numer nie pokazuje, który to przypadek. GUS zabrania kopiowania rejestru automatycznymi zapytaniami, więc nie pobieraj szczegółów dla całej listy „Nowe”: powstałaby w ten sposób baza osób fizycznych i pojawiłby się obowiązek informacyjny z art. 14 RODO. Nie uruchamiaj raportów zbiorczych równolegle, a po błędzie przejściowym czekaj minuty, nie sekundy. Pierwsze wywołanie po nocnym zamknięciu sesji przez GUS (03:20 czasu polskiego) może zgłosić jeden błąd przejściowy. GUS udostępnia tylko ostatnie 7 dni.
- `lookup_ceidg` odpowiada na jedno pytanie na wywołanie, dla jednego NIP naraz: bez wyszukiwania po nazwisku czy adresie, bez wyliczania, bez zbierania danych przedsiębiorców i bez zapisywania ich w bazie. Używa Twojego tokenu (osobistego tokenu JWT z biznes.gov.pl, powiązanego z Tobą: trzymaj go na swoim komputerze, poza logami i repozytoriami; CEIDG pozwala na 1000 zapytań na 60 minut). Zwraca to, co CEIDG publikuje: imię i nazwisko właściciela, adres działalności (może być adresem domowym) i kody PKD, bez danych kontaktowych; używaj go do identyfikacji firmy, nie do profilowania osoby. Spółek nie ma w CEIDG (użyj `lookup_company`).
- GUGiK nie publikuje warunków korzystania, limitu zapytań ani wymogu wskazania źródła dla ULDK i UUG, ale blokuje adresy IP, z których idzie bardzo wiele zapytań (progu nie podano). Używaj ich do pojedynczych wyszukiwań: bez masowego pobierania działek i adresów, bez równoległego zalewania usługi, bez pętli po identyfikatorach czy współrzędnych. Biblioteki nigdy nie ponawiają zapytań, a zarejestrowane przez `AddUldkClient` lub `AddUugClient` otwierają najwyżej 4 połączenia na usługę; serwer MCP ponawia raz zapytanie, które zawiodło z przyczyn przejściowych. Przy większych potrzebach najpierw skontaktuj się z GUGiK (`uslugi.iip@gugik.gov.pl`). Wskazanie źródła (GUGiK, ULDK/UUG) to dobra praktyka, nie wymóg; każdy wynik `find_parcel` i `geocode_address` zawiera źródło i czas pobrania. Dane o działkach to rekordy ewidencji gruntów i budynków (EGiB), tylko informacyjnie.
- Transakcje w RCN to wpisy w jawnym rejestrze, ale opisują, ile ludzie zapłacili za swoje mieszkania. Biblioteka zwraca każde opublikowane pole, także imię i nazwisko notariusza oraz numer aktu (`RcnTransaction.Fields`); narzędzie `property_prices` pokazuje numer aktu oraz kupującego i sprzedającego tylko według rodzaju, nigdy notariusza. Nie używaj żadnego z nich do profilowania osób ani do ustalania, kto kupił lub sprzedał daną nieruchomość. RCN nie ma pola z numerem księgi wieczystej (KW); uwagi w wolnym tekście (`NIER_OPIS` i pola `*_INFO`) trafiają do `Fields` w takiej postaci, w jakiej je opublikowano, narzędzie MCP nie udostępnia `Fields`, a nic tu nie łączy transakcji ani działki z numerem księgi wieczystej. GUGiK nie publikuje limitu dla RCN: wysyłaj pojedyncze zapytania z ograniczeniem (klient wysyła jedno zapytanie z limitem `count` na stronę liczącą 500 wierszy), bez masowego pobierania rejestru i bez pętli po obszarach czy okresach. Dane są opóźnione o miesiące, a cena za m² jest wyliczana z wiersza lokalu: tylko informacyjnie, to nie wycena. Każdy wynik `property_prices` zawiera źródła i czas pobrania.
- Bez scrapingu, bez masowego pobierania i nigdy numerów ksiąg wieczystych (KW): narzędzia do działek i cen nieruchomości nie przyjmują ani nie zwracają ich, tak samo jak danych właścicieli, a nic w tym projekcie nie łączy działki z numerem księgi wieczystej. Nie próbuj budować takiego połączenia z danych o działkach.

## Możliwe kolejne kroki

Pomysły, nie zobowiązania: więcej danych o nieruchomościach (na przykład plany zagospodarowania). Jeśli by Ci się przydały, [otwórz issue](https://github.com/JacekSmi/PolishOpenData/issues), aby dać znać.

## Współpraca i licencja

Licencja MIT. Komponenty zewnętrzne i ich licencje: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Zasady współpracy: [CONTRIBUTING.md](CONTRIBUTING.md).
