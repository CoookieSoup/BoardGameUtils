# Architektūros dokumentas

**Projektas**  BoardGameUtils – internetinė sistema stalo žaidimų žaidėjams. Žaidėjai susikuria žaidimo kambarį („Nemesis“), prisijungia prie jo su kodu ir slaptažodžiu, rašosi bendrame ir privačiame pokalbyje, o sistema kiekvienam žaidėjui slapta išdalija po du tikslus pagal žaidimo taisykles. Kiekvienas kambarys yra atskiras klientas (organizacija).

## Projektavimas galutinėje sistemoje

**Naudotojo veiksmas**  Kambario vedėjas paspaudžia **Start Game**. Įvestis – kambario kodas URL adrese ir vedėjo prieigos raktas (`Authorization: Bearer <token>`). Sistema patikrina, ar kreipiasi vedėjas ir ar kambarys dar laukimo būsenos, kiekvienam žaidėjui išdalija po vieną kooperatyvinį ir vieną savanaudišką tikslą, juos išsaugo ir per SignalR praneša visiems kambario žaidėjams. Kiekvienas žaidėjas savo naršyklėje mato tik savo du tikslus ir gali pasirinkti vieną.

Pavyzdys: kambaryje 4 žaidėjai. Tinkami tik tikslai, kurių `MinPlayers <= 4`, todėl K7 ir S5 niekam nepaskiriami. Rezultatas – 8 skirtingi tikslai, po 1 kooperatyvinį ir 1 savanaudišką kiekvienam žaidėjui.

### Sistemos schema

```mermaid
flowchart LR
    N["Vedėjas"] -->|"paspaudžia Start Game"| S["React sąsaja<br/>RoomPage + AsyncButton"]
    S -->|"POST /api/rooms/{code}/start<br/>Bearer token"| MW["Token middleware<br/>Program.cs"]
    MW -->|"token -> Player<br/>TenantId, PlayerId"| DB
    MW --> C["RoomsController.Start"]
    C -->|"ar vedėjas?"| R["Room.Start()<br/>taisyklė: būsena Lobby, >= 2 žaidėjai"]
    C --> D["ObjectiveDealer.Deal<br/>taisyklės: MinPlayers, 1+1, unikalūs<br/>Validate()"]
    C -->|"SaveChanges<br/>vienas įrašymas"| DB[("PostgreSQL<br/>užklausų filtras pagal TenantId")]
    C -->|"GameStarted"| H["LobbyHub (SignalR)"]
    H -->|"pranešimas"| S
    S -->|"GET /api/rooms/{code}/objectives"| C
```

| Komponentas schemoje | Atsakomybė šiame scenarijuje | Vieta galutiniame kode |
| --- | --- | --- |
| React sąsaja | Siunčia užklausą su raktu iš `sessionStorage`; mygtukas išjungiamas, kol užklausa vykdoma, kad nebūtų dvigubo paleidimo; gavusi `GameStarted` įkelia savo tikslus | [RoomPage.tsx](../BoardgameUtils/client/src/RoomPage.tsx), [AsyncButton.tsx](../BoardgameUtils/client/src/components/AsyncButton.tsx), [roomsApi.ts](../BoardgameUtils/client/src/requests/roomsApi.ts) |
| Token middleware | Pagal raktą randa žaidėją duomenų bazėje ir užklausai nustato `TenantId` ir `PlayerId` | [Program.cs:69](../BoardgameUtils/server/Program.cs#L69), `TenantContext` – [Program.cs:11](../BoardgameUtils/server/Program.cs#L11) |
| RoomsController.Start | Įkelia kambarį (tik savo kliento), patikrina vedėjo rolę, kviečia taisykles, išsaugo, praneša | [RoomsController.cs:160](../BoardgameUtils/server/Controllers/RoomsController.cs#L160) |
| Room.Start | Taisyklė: žaidimą galima pradėti tik vieną kartą ir tik su bent 2 žaidėjais | [Room.cs:89](../BoardgameUtils/server/Models/Room.cs#L89) |
| ObjectiveDealer.Deal | Pagrindinis modulis: atrenka tinkamus tikslus, sumaišo, kiekvienam žaidėjui duoda 1 kooperatyvinį ir 1 savanaudišką, galiausiai patikrina rezultatą `Validate` | [ObjectiveDealer.cs:5](../BoardgameUtils/server/Services/ObjectiveDealer.cs#L5), [ObjectiveDealer.cs:64](../BoardgameUtils/server/Services/ObjectiveDealer.cs#L64) |
| AppDbContext | Kiekvienai užklausai automatiškai taiko filtrą `TenantId == prisijungusio žaidėjo TenantId` | [AppDbContext.cs](../BoardgameUtils/server/Data/AppDbContext.cs) |
| LobbyHub | Laiko SignalR grupes ir perduoda pranešimus `GameStarted`, `PlayersChanged`, `ChatChanged` | [LobbyHub.cs](../BoardgameUtils/server/Hubs/LobbyHub.cs) |
| PostgreSQL | Saugo kambarius, žaidėjus, tikslus ir žinutes | [compose.yaml](../BoardgameUtils/compose.yaml) |

**Pasirinkimas ir jo pagrindimas**  Taisyklės laikomos toje klasėje, kuriai priklauso duomenys, o kontroleris tik įkelia duomenis, kviečia metodą, išsaugo ir grąžina atsakymą.

- `Room` būsenos savybės (`State`, `Players`, `MaxPlayers`, `Password`) turi `private set`, o keičiamos tik metodais `Start()`, `AddPlayer()`, `AddMessage()`, `RevealObjectives()`, kurie tikrina taisykles ([Room.cs](../BoardgameUtils/server/Models/Room.cs)). Kambarys kuriamas tik per `Room.Create`, nes konstruktorius privatus – todėl neįmanoma sukurti kambario be patikrų.
- Tikslo pasirinkimas – `Player.ChooseObjective` ([Player.cs:32](../BoardgameUtils/server/Models/Player.cs#L32)), vardo patikra – `Player` konstruktoriuje.
- `ObjectiveDealer.Deal(room, catalog)` gauna tikslų katalogą kaip parametrą (numatytas – „Nemesis“ katalogas). Tai priklausomybės perdavimas: testas gali paduoti sumažintą katalogą (I etapo „klaidos“ scenarijus), o kitam žaidimui pakaktų kito katalogo, nekeičiant dalijimo logikos.
- Visos taisyklių klaidos yra `InvalidOperationException`, todėl kontroleris jas vienodai paverčia naudotojui rodomu pranešimu.

Kokią problemą tai išsprendė: anksčiau dalis patikrų buvo kontroleryje (pvz., vardo patikra, tikslo pasirinkimas), todėl tą pačią taisyklę reikėjo kartoti keliose vietose ir ją buvo galima apeiti tiesiog priskiriant savybę. Dabar taisyklę reikia keisti vienoje vietoje, ir ją galima testuoti be duomenų bazės ar HTTP (testai tiesiogiai kviečia `Room` ir `ObjectiveDealer`). Tai atitinka vienos atsakomybės principą (SRP): kontroleris atsako už HTTP, modelis – už žaidimo taisykles.

**Nedidelis pakeitimas ir testas**  Tarkime, žaidimą reikia leisti pradėti tik su bent 3 žaidėjais. Pakeisčiau vieną konstantą `MinPlayerCount` iš 2 į 3 ([Room.cs:5](../BoardgameUtils/server/Models/Room.cs#L5)); ją naudoja ir `Start()`, ir `Create()`, todėl kito kodo keisti nereikia. Testas: kambarys su 2 žaidėjais – `room.Start()` meta `InvalidOperationException` su pranešimu „Not enough players.“, o `room.State` lieka `Lobby`; kambarys su 3 žaidėjais – `room.State` tampa `Playing`, o `ObjectiveDealer.Deal(room)` grąžina 6 tikslus.

Per gynimą paleidžiami II etapo testai (`npm test`, aplankas `BoardgameUtils`). Su šiuo sprendimu susiję:
- `Deal_ManyTimes_EachGetsOneCoopAndOneSelfish_AllDistinct_AllAllowed` ([ObjectiveDealerTests.cs:67](../BoardgameUtils/Server.Tests/ObjectiveDealerTests.cs#L67)) – dalijimo taisyklės galioja 2–5 žaidėjams;
- `Deal_NotEnoughSelfishObjectives_Throws_AndAssignsNothing` ([ObjectiveDealerTests.cs:102](../BoardgameUtils/Server.Tests/ObjectiveDealerTests.cs#L102)) – su sumažintu katalogu niekas nepaskiriama ir grąžinama aiški klaida;
- `AddPlayer_AfterGameStarted_IsRejected` ([ObjectiveDealerTests.cs:90](../BoardgameUtils/Server.Tests/ObjectiveDealerTests.cs#L90)) – `Room` taisyklė neleidžia prisijungti prasidėjus žaidimui.

## Pagrindinis kokybės atributas

**Atributas ir įgyvendintas sprendimas**  Našumas (angl. performance): sistema turi teisingai ir greitai aptarnauti daug vienu metu vykstančių žaidimų. Visi kambariai (klientai) naudoja tą patį serverį ir tą pačią duomenų bazę, todėl daug aktyvių kambarių neturi sukelti klaidų nė viename iš jų. Tai užtikrina šie sprendimai:

1. Visos užklausos asinchroninės (`async`/`await` su EF Core). Kol viena užklausa laukia duomenų bazės, serveris tuo metu aptarnauja kitas.
2. API be būsenos: kiekvienai užklausai kuriami nauji `TenantContext` ir `AppDbContext` (`AddScoped`), duomenys laikomi tik PostgreSQL. Užklausos viena nuo kitos nepriklauso, todėl vykdomos lygiagrečiai, o prireikus galima paleisti kelis serverio procesus.
3. Kiekvienas veiksmas – kelios nedidelės užklausos į duomenų bazę ir vienas `SaveChanges` (pvz., `Start` vienu įrašymu išsaugo kambario būseną ir visus tikslus).
4. SignalR siunčia tik trumpą pranešimą „pasikeitė“, o duomenis klientas pats atsisiunčia per API, todėl serveris per atviras jungtis nesiunčia didelių duomenų.

**Pakartojamas bandymas**  Įrankis – k6, scenarijus [loadtest/rooms.js](../BoardgameUtils/loadtest/rooms.js). Kiekvienas virtualus naudotojas viename kambaryje atlieka pagrindinį scenarijų: vedėjas sukuria kambarį, prisijungia antras žaidėjas, vedėjas parašo žinutę ir pradeda žaidimą, abu žaidėjai atsisiunčia savo tikslus ir pasirenka po vieną (8 užklausos kambariui). Visi kambariai pradedami vienu metu. Tikrinamas kiekvienas atsakymas ir tai, kad kiekvienas žaidėjas gavo 1 kooperatyvinį ir 1 savanaudišką tikslą.

Pagrindinis matavimas atliekamas įdiegtoje sistemoje Render nemokamame plane (serveris ir PostgreSQL), nes tai fiksuota aplinka, kurioje bandymą gali pakartoti bet kas, o rezultatas nepriklauso nuo kompiuterio. Paleidimas iš aplanko `BoardgameUtils`: `npm run loadtest`. Pirmas paleidimas tik „pažadina“ serverį, matuojamas antras.

| Sėkmės kriterijus | Faktinis rezultatas | Išvada |
| --- | --- | --- |
| Render nemokamame plane 50 kambarių vienu metu (100 žaidėjų, 400 užklausų): 0 % nepavykusių užklausų, visos patikros sėkmingos, 95 % užklausų atsakoma greičiau nei per 3 s | 0 iš 400 užklausų nepavyko, visos patikros sėkmingos, p95 = 1,79–2,2 s, apie 35 užklausos/s | Tikslas pasiektas |

Su 100 kambarių Render: 0 iš 800 užklausų nepavyko, bet p95 = 3,8–5,6 s. Ribą lemia nemokamo plano procesorius ir lėta duomenų bazė (vienas įrašymas trunka apie 100 ms, matyti Render žurnale).

**Papildomi matavimai vietoje**  Tas pats scenarijus su 1000 kambarių: `npm run loadtest:local` (po `npm start`) arba `npm run loadtest:docker` (po `docker compose up --build`). Aplinka: Docker Compose, k6 Docker tinkle tame pačiame kompiuteryje (Intel i7-7700HQ, 16 GB RAM), serveris prieš matavimą „įšildytas“:

| Kambarių vienu metu | Užklausų | Nepavyko | Mediana | p95 | Užklausų/s |
| --- | --- | --- | --- | --- | --- |
| 100 | 800 | 0 % | 77 ms | 139 ms | ~1 070 |
| 500 | 4 000 | 0 % | 442 ms | 610 ms | ~1 100 |
| 1 000 | 8 000 | 0 % | 915 ms | 1,19 s | ~1 080 |
| 2 000 | 16 000 | 0 % | 2,09 s | 2,72 s | ~950 |
| 5 000 | 40 000 | 0 % | 6,17 s | 7,34 s | ~830 |

**Ribos ir išvados**  Render nemokamame plane serveris apdoroja apie 35 užklausas per sekundę, vietoje – apie 1 100. Didėjant kambarių skaičiui klaidų neatsiranda, bet užklausos ilgiau laukia eilėje: su 100 kambarių p95 = 139 ms, su 1000 – apie 1–2 s, su 5000 – 7,34 s. Didžiausiuose bandymuose k6 veikia tame pačiame kompiuteryje ir užima dalį procesoriaus, todėl pralaidumas sumažėja iki ~830 užklausų/s. Po pirmųjų matavimų pridėti indeksai `Players.Token` (pagal jį kiekvienoje užklausoje ieško middleware) ir `Rooms.Code`, išjungtas kiekvienos SQL užklausos registravimas žurnale, o debesyje ribojamas duomenų bazės jungčių skaičius (`Maximum Pool Size=20`). Galimas tolesnis patobulinimas – keli serverio procesai (API be būsenos) su bendru SignalR „backplane“. Tikslų dalijimo taisyklių teisingumą papildomai tikrina vienetiniai testai (skyrius „Nedidelis pakeitimas ir testas“).

## SaaS veikimas ir paleidimas

**Prisijungimas ir klientų izoliacija**  Kiekvienas kambarys yra atskiras klientas (`Tenant`). Sukūrus kambarį ar prisijungus prie jo, serveris žaidėjui sugeneruoja atsitiktinį 64 simbolių raktą ([Player.cs](../BoardgameUtils/server/Models/Player.cs)). Kiekvienoje užklausoje middleware ([Program.cs:69](../BoardgameUtils/server/Program.cs#L69)) pagal raktą randa žaidėją ir nustato jo `TenantId`. `AppDbContext` visoms lentelėms (`Rooms`, `Players`, `PlayerObjectives`, `ChatMessages`) taiko užklausų filtrą `TenantId == prisijungusio žaidėjo TenantId`, todėl kito kliento įrašai užklausai tiesiog neegzistuoja. Kai A kambario žaidėjas su savo raktu užklausoje nurodė B kambario kodą: skaitymas (`GET /api/rooms/BBBBB/getPlayerInfo`) ir keitimas (`POST /api/rooms/BBBBB/messages`, `POST /api/rooms/BBBBB/start`) grąžino „Room not found“, o B kambario duomenys nepasikeitė. Be rakto ar su neteisingu raktu – tas pats rezultatas. Žingsniai – [README](../README.md), skyrius „Isolation between organisations“; automatinis testas `TenantA_CannotSee_TenantB_Room`. Kambario viduje privačias žinutes mato tik siuntėjas ir gavėjas ([RoomsController.cs:368](../BoardgameUtils/server/Controllers/RoomsController.cs#L368)).

**Rolės**  Dvi rolės: kambario vedėjas (`IsLobbyLeader`) ir žaidėjas. Veiksmas – žaidimo pradėjimas. Serveris tikrina rolę [RoomsController.cs:173](../BoardgameUtils/server/Controllers/RoomsController.cs#L173) (taip pat tikslų atskleidimui – [RoomsController.cs:213](../BoardgameUtils/server/Controllers/RoomsController.cs#L213)). Su vedėjo raktu `POST /api/rooms/{code}/start` grąžina sėkmę ir išdalija tikslus; su paprasto žaidėjo raktu – „Only the lobby leader can start the game“, ir niekas nepasikeičia. Rolė nustatoma serveryje pagal raktą, ne pagal kliento siunčiamus duomenis.

**Kliento konfigūracija**  Kiekvienas kambarys turi savo nustatymą – didžiausią žaidėjų skaičių (`MaxPlayers`, 2–5), kurį vedėjas pasirenka kurdamas kambarį ir kuris saugomas to kambario įraše. Bandymas: sukuriamas kambarys A su `MaxPlayers = 2` ir kambarys B su `MaxPlayers = 5`, į kiekvieną bando prisijungti dar du žaidėjai. A: pirmas prisijungia, antram grąžinama „Room is full“ ([Room.cs:40](../BoardgameUtils/server/Models/Room.cs#L40)). B: abu prisijungia. Tas pats veiksmas tame pačiame serveryje elgiasi skirtingai, nes taisyklė skaito kiekvieno kambario nustatymą, o ne bendrą konfigūraciją.

**API užklausa**  Pavyzdys – `POST /api/rooms/{code}/start`. Viskas, ko reikia, gaunama iš pačios užklausos ir duomenų bazės: kas kreipiasi – iš `Authorization` rakto, ieškant žaidėjo duomenų bazėje; koks kambarys, jo būsena ir žaidėjai – iš PostgreSQL; rezultatas iškart įrašomas į PostgreSQL. `TenantContext` ir `AppDbContext` kuriami kiekvienai užklausai iš naujo (`AddScoped`), serverio atmintyje tarp užklausų nieko nelaikoma, todėl tą pačią užklausą galėtų aptarnauti ir kitas serverio procesas. Išimtis, kuri nekeičia duomenų: SignalR grupės (tik pranešimai „kažkas pasikeitė“ – po jų klientas pats atsisiunčia duomenis per API) laikomos proceso atmintyje; keliems procesams SignalR reikėtų bendro „backplane“ (pvz., Redis).

**Vietinis paleidimas**  Po pradinio paruošimo (iš aplanko `BoardgameUtils` – `cp .env.example .env` ir `.env` faile nustatyti `POSTGRES_PASSWORD`, aprašyta [README](../README.md) skyriuje „Run in Docker“) sistema paleidžiama viena komanda:

```
docker compose up --build
```

[compose.yaml](../BoardgameUtils/compose.yaml) iš `.env` perduoda: `POSTGRES_USER` ir `POSTGRES_PASSWORD` – duomenų bazei ir serveriui (kaip `ConnectionStrings__Default`), `CLIENT_ORIGIN` – serveriui (`ClientOrigin`, leidžiamas CORS adresas), `API_URL` – klientui kaip `VITE_API_URL` jo surinkimo metu. Serveris paleidžiamas tik kai duomenų bazė sveika (`healthcheck`), o paleidžiamas pats pritaiko migracijas ir įrašo pavyzdinius duomenis.

## Architektūros dokumentas ir AI

### Kas pasikeitė nuo I etapo ir kodėl

**Pradinis projektas**  [I etapo dokumentas](../1-etapo-pateikimo-sablonas%20uni.pdf).

| I etapo planas | Galutinis sprendimas | Pakeitimo priežastis ir pasekmė |
| --- | --- | --- |
| Paskyrų kūrimas neįeina į apimtį, klientų atskyrimas neaprašytas | Kiekvienas kambarys – atskiras klientas (`Tenant`), prisijungiama su kambario kodu ir slaptažodžiu, kiekvienas žaidėjas gauna raktą | III etapas reikalauja kelių klientų izoliacijos. Raktas be paskyrų išlaikė I etapo apimtį, o izoliacija įgyvendinta vienoje vietoje (užklausų filtrai) |
| SignalR – gyvam susirašinėjimui | Visi veiksmai (žinutės, pradėjimas, pasirinkimas) – per REST API; SignalR tik praneša „pasikeitė“ | Taip API tampa be būsenos (duomenys tik PostgreSQL), lengviau tikrinti teises ir testuoti. Pasekmė – po pranešimo klientas daro papildomą užklausą |
| Vedėjas atskirai pradeda tikslų pasirinkimo etapą | Žaidėjai renkasi iškart po dalijimo; vedėjas vietoje to gali „atskleisti“ visų pasirinktus tikslus | Atskiras etapas žaidėjams nieko nedavė; atskleidimas naudingesnis žaidimo pabaigoje |
| Kokybės atributas – patikimumas: prieš paskiriant tikrinti, ar tikslas jau paskirtas ir ar tinka žaidėjų skaičiui | Kokybės atributas – našumas esant apkrovai, matuojamas k6 apkrovos testu. Dalijimo taisyklės liko: atranka pagal `MinPlayers`, maišymas, `Validate` po dalijimo ir 4000 dalijimų testas | Gauta pastaba, kad dalijimo teisingumo testas netinka kaip kokybės atributo įrodymas. Našumą galima išmatuoti skaičiais (klaidų dalis, atsakymo laikas, pralaidumas) |
| Klaidų pranešimai lietuviškai („Nepakanka savanaudiškų tikslų: reikia 3, yra 2“) | Tas pats pranešimas angliškai („Not enough selfish objectives: need 3, have 2“) | Visa sąsaja angliška |
| AI asistentas žaidimo taisyklėms (jei liks laiko) | Neįgyvendintas | Pasirinktas papildomas kriterijus – diegimas debesyje |
| Diegimas neplanuotas | Docker Compose vietiniam paleidimui ir diegimas Render debesyje | III etapo reikalavimai |

### AI panaudojimas

AI naudojau programuodamas ir rašydamas dokumentaciją. Su AI paruošiau projekto struktūrą ir gavau vieno API endpointo bei SignalR ryšio pavyzdį. Pagal juos dalį endpointų ir sąsajos parašiau pats, likusią dalį – su AI. Visą kodą peržiūrėjau ir jį suprantu, išskyrus CSS, kuris sugeneruotas AI.

| Įrankis ir užduotis | Kas sugeneruota ir panaudota | Ką atmetėte ar perrašėte ir kodėl | Kaip patikrinote |
| --- | --- | --- | --- |
| Claude Code – projekto palyginimas su III etapo reikalavimais | Trūkstamų dalių sąrašas | Atsisakiau atskiro kliento nustatymo keitimo endpointo – pakanka kuriant kambarį pasirenkamo `MaxPlayers` | Palyginau su reikalavimų lentele |
| Claude Code – patikimumo sprendimas | Aiškūs klaidų pranešimai su skaičiais, `Validate`, klaidos grąžinimas naudotojui vietoj 500 | Atmečiau `Version` (Postgres `xmin`) lygiagretumo žymą ir `catch ... when` konstrukciją – sunkiai paaiškinama; vietoj to vienas išimties tipas ir išjungiamas mygtukas | `npm test`, kodo peržiūra |
| Claude Code – testai | Esamas 4 žaidėjų testas paverstas 1000 dalijimų testu 2–5 žaidėjams | Atsisakiau atskiro `npm` skripto rezultatams – paliktas vienas `npm test` | Testai praeina, išvestis išsaugota |
| Claude Code – sąsaja | `AsyncButton`, `AsyncForm` komponentai prieš dvigubą siuntimą; būsenos atkūrimas perkrovus puslapį | Pirmą variantą su `useState` ir `try/catch` puslapyje pakeičiau bendru komponentu – švariau | `tsc`, rankinis bandymas naršyklėje |
| Claude Code – modelių suvienodinimas | Taisyklės perkeltos į `Player`/`Room`, `private set`, privatus `Room` konstruktorius | – | `npm test`, EF patikra, kad duomenų bazės modelis nepasikeitė |
| Claude Code – apkrovos testas | k6 scenarijus, `npm` komandos, rezultatų suvestinė | Vietoj konfigūruojamo prisijungimų ribotuvo jį pašalinau visai; atsisakiau atskiro paleidimo skripto, kad testą būtų lengviau paaiškinti | Paleista su 100–5000 kambarių |
| Claude Code – diegimas debesyje | Render nustatymų žingsniai, CORS ir `rewrite` klaidų diagnostika | – | Visas scenarijus atliktas debesyje |

**AI kaip sistemos funkcija**  Sistemoje AI nenaudojamas.

## Papildomų balų įrodymai

**Diegimas debesyje** – Sistema veikia Render platformoje: PostgreSQL (Render Postgres), serveris (Web Service iš [server/Dockerfile](../BoardgameUtils/server/Dockerfile), `https://boardgameutils.onrender.com`) ir klientas (Static Site, `https://boardgameutils-1.onrender.com`). Debesyje parodomas visas pagrindinis scenarijus: kambario sukūrimas, prisijungimas iš kitos naršyklės, pokalbis, žaidimo pradėjimas ir tikslų pasirinkimas. Konfigūracija per aplinkos kintamuosius: serveriui `ConnectionStrings__Default`, `ClientOrigin`, `PORT=8080`; klientui `VITE_API_URL`; klientui pridėta taisyklė `/*` → `/index.html` (Rewrite), kad veiktų tiesioginės nuorodos ir puslapio perkrovimas. Diegimo kartojimas: Render automatiškai perdiegia abi paslaugas po kiekvieno `push` į `main`; naujoje aplinkoje pakanka sukurti tas pačias tris paslaugas su minėtais kintamaisiais. Migracijos ir pavyzdiniai duomenys pritaikomi automatiškai paleidus serverį.
