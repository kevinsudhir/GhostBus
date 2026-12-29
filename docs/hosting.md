# Putting the recorded demo online

There are two ways. [Why there is one without a server](decisions/008-a-demo-without-a-server.md).

## Without a server

The page plays the recording by itself in the browser. In `src/ghostbus-ui`:

```shell
npm ci
npm run build:recorded
```

Put the `dist-recorded` folder on any host for plain files, in any folder of a website.

On Railway, add a service from this repository and choose **Serve as a Website** in its settings. Set its root directory to `src/ghostbus-ui`, its type to **Static site**, its build command to `npm run build:recorded -- --outDir dist` and its output directory to `dist`, which is the only folder its builder copies. Static websites are free there.

After changing the rules or the recording, start the demo with `docker compose up --build`, and save its answers again with `npm run results -- http://localhost:8080`. Adding `--check` only compares them, which is what CI does.

## With the application

This copy plays the recording in a loop. It never uses live data, and it ignores a Bus Open Data Service key even if one is set. These steps are for [Railway](https://railway.com), but any host that runs containers will do.

Everyone sees the same moment of the recording, like a television channel. Visitors can only read, so nobody can change it for anyone else.

### Settings for a public copy

| Setting | Value | Why |
|---|---|---|
| `Hosting__RecordingOnly` | `true` | Plays the recording whatever else is set |
| `Hosting__VisitorAddressHeader` | `X-Real-IP` | Visitors arrive through the host's proxy. Without this, they would all share one visitor's limits |

Only set the header if the host's proxy always writes it, because the application believes it. Railway's does.

### Limits for each visitor

| What | Limit |
|---|---|
| Open maps | 20 at once |
| Whole pictures of the city, for each map | 10 in 10 seconds, then the map is disconnected |
| API requests | 100 in 10 seconds |
| Route lines, which a first visit loads together | 1,000 in 10 seconds |

### On Railway

Create one project with two services, both in Amsterdam (EU West), with one copy of each.

**`database`**, from the image `imresamu/postgis:17-3.5-alpine`:

- A volume at `/var/lib/postgresql/data`.
- Variables: `POSTGRES_DB=ghostbus`, `POSTGRES_USER=ghostbus`, `POSTGRES_PASSWORD=${{secret(32)}}` and `PGDATA=/var/lib/postgresql/data/pgdata`. PostgreSQL needs an empty folder, and a new volume is not quite empty.
- Start command: `docker-entrypoint.sh postgres -c shared_buffers=128MB -c synchronous_commit=off -c max_wal_size=256MB`
- No public address.

**`app`**, from this repository, which Railway builds with the `Dockerfile`:

- Variables: the two settings above, `PORT=8080`, and
  `ConnectionStrings__GhostBus=Host=${{database.RAILWAY_PRIVATE_DOMAIN}};Database=ghostbus;Username=ghostbus;Password=${{database.POSTGRES_PASSWORD}};Maximum Pool Size=20`
- Health check: `/health`.
- A public address that points to port 8080.
- Serverless off, so that it never sleeps.

The first start prepares the recording, which takes a minute or two. Later starts are quicker, because the result is kept in the database.
