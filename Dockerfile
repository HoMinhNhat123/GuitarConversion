# syntax=docker/dockerfile:1.7
# One image: ASP.NET Core API + built React app + Audiveris for PDF recognition.

# ---- frontend ----
FROM node:26-bookworm-slim AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# ---- backend ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY Directory.Build.props ./
COPY engine/GuitarConversion.Engine/GuitarConversion.Engine.csproj engine/GuitarConversion.Engine/
COPY backend/MyApp.Api.csproj backend/
RUN dotnet restore backend/MyApp.Api.csproj
COPY engine/ engine/
COPY backend/ backend/
RUN dotnet publish backend/MyApp.Api.csproj -c Release -o /app --no-restore

# ---- Audiveris (optical music recognition), pinned and checksum-verified ----
FROM ubuntu:24.04 AS audiveris
ARG AUDIVERIS_VERSION=5.11.0
ARG AUDIVERIS_SHA256=f20113aaa33b3149ec8d6a09b2a7963360e65fafd92d69389987a85bbc3ec7a3
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl && rm -rf /var/lib/apt/lists/*
# The .deb's post-install script only registers a desktop menu entry, which fails headless; unpacking is enough.
RUN curl -fsSL --retry 5 --retry-all-errors -o /tmp/audiveris.deb \
      "https://github.com/Audiveris/audiveris/releases/download/${AUDIVERIS_VERSION}/Audiveris-${AUDIVERIS_VERSION}-ubuntu24.04-x86_64.deb" \
 && echo "${AUDIVERIS_SHA256}  /tmp/audiveris.deb" | sha256sum -c - \
 && dpkg-deb -x /tmp/audiveris.deb /extract \
 && rm /tmp/audiveris.deb

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
RUN apt-get update \
 && apt-get install -y --no-install-recommends \
      fontconfig fonts-dejavu-core libfreetype6 libasound2t64 libgtk-3-0t64 \
      libx11-6 libxext6 libxi6 libxrender1 libxtst6 tesseract-ocr tesseract-ocr-eng \
 && rm -rf /var/lib/apt/lists/*
COPY --from=audiveris /extract/opt/audiveris /opt/audiveris

WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /src/frontend/dist ./wwwroot

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Storage__Root=/data \
    Omr__AudiverisPath=/opt/audiveris/bin/Audiveris
RUN mkdir -p /data && chown "$APP_UID" /data
VOLUME /data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "MyApp.Api.dll"]
