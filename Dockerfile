# Eleos Hope - parametrized multi-stage image for Api, Worker and Gateway.
# Build examples (from the repo root):
#   docker build --build-arg PROJECT=src/EleosHope.Api/EleosHope.Api.csproj \
#                --build-arg ASSEMBLY=EleosHope.Api -t eleos-hope-api:dev .
# docker-compose.dev.yml (profile "app") builds the three images this way.
# No secret ever enters the image: configuration arrives by environment.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT
WORKDIR /src
# Central package/build props first, so restore is cached until they change.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet restore "$PROJECT"
RUN dotnet publish "$PROJECT" --configuration Release --no-restore \
      --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
# Npgsql probes libgssapi_krb5 at startup; without it every container
# logs a noisy "Cannot load library" error. Install it (no Kerberos
# use, just silences the probe).
RUN apt-get update \
 && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
 && rm -rf /var/lib/apt/lists/*
ARG ASSEMBLY
ENV ASSEMBLY=$ASSEMBLY
WORKDIR /app
COPY --from=build /app/publish ./
# DataProtection keys and development auth certificates directories,
# owned by the non-root runtime user.
# The api mounts the named volume api-data-protection-keys here
# (DATA_PROTECTION_KEYS_PATH); a fresh named volume inherits the
# ownership of the image directory it covers, so this directory must
# exist in the image with app ownership. Without it the volume is
# created root-owned and login dies with "Permission denied" writing
# the first key. A volume already created root-owned keeps that
# ownership: remove it once (docker volume rm) so it is recreated
# from this image; it holds only DataProtection keys, never data.
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys /home/app/.aspnet/AuthCertificates /home/app/.eleos/mail-oauth \
 && chown -R $APP_UID /home/app/.aspnet /home/app/.eleos
# Run as the image's non-root user.
USER $APP_UID
ENTRYPOINT ["sh", "-c", "exec dotnet ${ASSEMBLY}.dll"]
