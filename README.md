# BoardGameUtils

Architecture document: [docs/architektura.md](docs/architektura.md)

## Requirements

| Tool | Version |
|---|---|
| .NET SDK | 10.0.401 |
| Node.js | 24.21.0 |
| PostgreSQL | 18 (must be running) |
| k6 | Only for the load test |

## Setup

Run these once, from the `BoardgameUtils` folder:

```
cd BoardgameUtils
npm install
npm install --prefix client
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=boardgameutils;Username=postgres;Password=YOUR_PASSWORD" --project server
```

Replace `YOUR_PASSWORD` with your PostgreSQL password. The database, its tables and the sample data are created automatically when the server starts.

## Run

```
npm start
```

The client opens at http://localhost:5173.

## Run in Docker

Requires Docker Desktop. Once, from the `BoardgameUtils` folder:

```
cp .env.example .env
```

Set `POSTGRES_PASSWORD` in `.env`, then run:

```
docker compose up --build
```

The client opens at http://localhost:5173 and the API at http://localhost:5018. The containers read their configuration from `.env`:

| Variable | Used by | Meaning |
|---|---|---|
| `POSTGRES_USER`, `POSTGRES_PASSWORD` | db, server | Database login, passed to the server as `ConnectionStrings__Default` |
| `CLIENT_ORIGIN` | server | Allowed CORS origin (`ClientOrigin`) |
| `API_URL` | client | API address baked into the client build (`VITE_API_URL`) |

## Deploy to Render

The live system runs on Render as three services. Render redeploys the server and the client automatically after every push to `main`. The server applies migrations and seeds the sample data on startup, so the database needs no manual setup.

| Service | Live URL |
|---|---|
| Server | https://boardgameutils.onrender.com |
| Client | https://boardgameutils-1.onrender.com |

To set it up in a new Render account:

1. **Database.** Create a **Postgres** service. From its info page, take the host, port, database, user and password.
2. **Server.** Create a **Web Service** from this GitHub repository:
   - Language: Docker
   - Root directory: `BoardgameUtils/server` (Render then uses [server/Dockerfile](BoardgameUtils/server/Dockerfile))
   - Environment variables:

     | Variable | Value |
     |---|---|
     | `ConnectionStrings__Default` | `Host=HOST;Port=5432;Database=DATABASE;Username=USER;Password=PASSWORD;Maximum Pool Size=20` built from step 1. The pool limit keeps the server from opening too many database connections at once under load |
     | `ClientOrigin` | The client's URL from step 3, with no trailing `/` |
     | `PORT` | `8080` |

3. **Client.** Create a **Static Site** from the same repository:
   - Root directory: `BoardgameUtils/client`
   - Build command: `npm install && npm run build`
   - Publish directory: `dist`
   - Environment variable `VITE_API_URL`: the server's URL from step 2
   - Under **Redirects/Rewrites**, add a rule with source `/*`, destination `/index.html` and action **Rewrite**, so that direct links and page refreshes work.
4. After setting `ClientOrigin` on the server, redeploy it. After changing `VITE_API_URL`, redeploy the client, because the value is built into the client.

## Tests

```
npm test
```

## Quality attribute: performance

The load test uses [k6](https://k6.io/). Each simulated room goes through the main scenario: the leader creates the room, a second player joins, the leader sends a message and starts the game, and both players load their objectives and choose one. Every response is checked, including that each player gets one cooperative and one selfish objective. A run passes when no request fails, every check passes and 95% of requests finish within 3 seconds.

The main test runs against the deployed system on Render's free plan with 50 rooms at the same time. Install k6 (`winget install k6 --source winget`), then from the `BoardgameUtils` folder run:

```
npm run loadtest
```

Run it once first to wake the server up, and use the result of the second run. The free plan sleeps when idle, so the first run is much slower. Latest result: 0 of 400 requests failed, every check passed, p95 1.79–2.2 s.

The same test can run against your own machine with 1,000 rooms. Start the app first, then run the test in a second terminal:

| App started with | Test command | Needs |
|---|---|---|
| `npm start` | `npm run loadtest:local` | k6 |
| `docker compose up --build` | `npm run loadtest:docker` | Docker Desktop |

Results from Docker on an Intel i7-7700HQ with 16 GB RAM, with the server and k6 on the same machine:

| Rooms at once | Requests | Failed | Checks passed | Median | p95 | Requests per second |
|---|---|---|---|---|---|---|
| 100 | 800 | 0% | 100% | 77 ms | 139 ms | ~1,070 |
| 500 | 4,000 | 0% | 100% | 442 ms | 610 ms | ~1,100 |
| 1,000 | 8,000 | 0% | 100% | 915 ms | 1.19 s | ~1,080 |
| 2,000 | 16,000 | 0% | 100% | 2.09 s | 2.72 s | ~950 |
| 5,000 | 40,000 | 0% | 100% | 6.17 s | 7.34 s | ~830 |

The server handles about 1,000 requests per second. More rooms do not cause errors, but requests wait longer. Run k6 inside Docker as above: when it runs on Windows against Docker's published port, Docker Desktop refuses some connections when hundreds open at once.

## Objective dealing trial

Objectives must always be dealt by the rules. This is checked by the `Deal_` tests that `npm test` runs. The latest results are in [docs/reliability-results.txt](docs/reliability-results.txt).

| Success criterion | Trial | Latest result |
|---|---|---|
| Every player gets exactly one cooperative and one selfish objective, no objective is dealt twice, and no objective needs more players than are in the room | Deal 1000 times each for 2, 3, 4 and 5 players and check every deal | 4000 deals, all passed |
| When there are not enough objectives, nothing is dealt and the error says what is missing | 3 players, only 2 eligible selfish objectives | Error "Not enough selfish objectives: need 3, have 2", nothing dealt |

## Configuration

| Setting | Where | Meaning |
|---|---|---|
| `ConnectionStrings:Default` | .NET user secrets | PostgreSQL connection |

Each room is its own organisation. When a player joins or creates a room, the server returns a token. The client sends it with every request, and the server uses it to decide which room's data the player can see.

## Sample data

| Organisation | Tenant ID | Room code | Password | Players |
|---|---|---|---|---|
| Room AAAAA | 1 | `AAAAA` | `apple` | Player1, Player2 |
| Room BBBBB | 2 | `BBBBB` | `banana` | Player3, Player4 |

## Demo

### Main scenario

1. Open http://localhost:5173, enter a name, a max player count from 2 to 5 and a room password, then click **Create Room**.
2. Copy the room code from the end of the URL.
3. Open http://localhost:5173 in a second tab, enter another name, the code and the password, then click **Join Room**. Both players appear in both tabs.
4. Write a message in the chat and click **Send**. It appears in both tabs.
5. In the first tab, click **Start Game**. Each tab shows two objectives.
6. Click one objective in each tab. The chosen objective appears next to the player's name.

### Errors and conflicts

1. In a third tab, try to join the same room. You get "Game has already started".
2. Create a new room and click **Start Game** while alone in it. You get "Not enough players."

### Isolation between organisations

Run these in Git Bash and replace `TOKEN` with the token from step 1.

1. Join room `AAAAA` as a new player and keep the token from the response:

   ```
   curl -X POST http://localhost:5018/api/rooms/AAAAA/join -H "Content-Type: application/json" -d "{\"name\":\"Tester\",\"password\":\"apple\"}"
   ```

2. Read your own room with that token. This works and lists the players:

   ```
   curl -H "Authorization: Bearer TOKEN" http://localhost:5018/api/rooms/AAAAA/getPlayerInfo
   ```

3. Read room `BBBBB` with the same token. You get `"Room not found"`, because it belongs to another organisation:

   ```
   curl -H "Authorization: Bearer TOKEN" http://localhost:5018/api/rooms/BBBBB/getPlayerInfo
   ```

4. Try to change room `BBBBB` with the same token by sending a message and starting its game. Both return `"Room not found"` and nothing changes in room `BBBBB`:

   ```
   curl -X POST -H "Authorization: Bearer TOKEN" -H "Content-Type: application/json" -d "{\"text\":\"hi\"}" http://localhost:5018/api/rooms/BBBBB/messages
   curl -X POST -H "Authorization: Bearer TOKEN" http://localhost:5018/api/rooms/BBBBB/start
   ```
