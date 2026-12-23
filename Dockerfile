# The build runs on this computer's own processor, and only the last stage depends on the target.
FROM --platform=$BUILDPLATFORM node:26-alpine AS ui
WORKDIR /ui
COPY src/ghostbus-ui/package*.json ./
RUN npm ci
COPY src/ghostbus-ui ./
RUN npm run build

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS server
ARG TARGETARCH
WORKDIR /source
COPY global.json Directory.Build.props .editorconfig ./
COPY src/GhostBus.Core/*.csproj src/GhostBus.Core/
COPY src/GhostBus.Web/*.csproj src/GhostBus.Web/
RUN dotnet restore src/GhostBus.Web -a $TARGETARCH
COPY src/GhostBus.Core src/GhostBus.Core
COPY src/GhostBus.Web src/GhostBus.Web
RUN dotnet publish src/GhostBus.Web -a $TARGETARCH --no-restore --no-self-contained -o /app

# Has no shell or package manager, and does not run as root. "Extra" adds the time zones needed for UK times.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=server /app ./
COPY --from=ui /ui/dist ./wwwroot
COPY data/demo ./data/demo
EXPOSE 8080
ENTRYPOINT ["./GhostBus.Web"]
