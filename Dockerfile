# API + front de Urgencias (equipo 10). Se construye desde la raíz del repositorio:
#   docker compose build
# Etapa 1: compila con el SDK. Etapa 2: solo el runtime, sin código fuente ni SDK.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Primero solo los .csproj: si no cambian, Docker reutiliza el restore y compila más rápido.
COPY nuget.config Directory.Build.props ./
COPY Urgencias.Domain/Urgencias.Domain.csproj Urgencias.Domain/
COPY Urgencias.Application/Urgencias.Application.csproj Urgencias.Application/
COPY Urgencias.Infrastructure/Urgencias.Infrastructure.csproj Urgencias.Infrastructure/
COPY Urgencias.Web/Urgencias.Web.csproj Urgencias.Web/
RUN dotnet restore Urgencias.Web/Urgencias.Web.csproj

COPY Urgencias.Domain/ Urgencias.Domain/
COPY Urgencias.Application/ Urgencias.Application/
COPY Urgencias.Infrastructure/ Urgencias.Infrastructure/
COPY Urgencias.Web/ Urgencias.Web/
RUN dotnet publish Urgencias.Web/Urgencias.Web.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Zonas horarias: el contrato pide fechas en hora local de México (TZ se fija en docker-compose).
RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata \
    && rm -rf /var/lib/apt/lists/*

# Carpeta de llaves compartidas entre réplicas (volumen). Se crea con el usuario sin privilegios.
RUN mkdir -p /app/llaves && chown "$APP_UID" /app/llaves

COPY --from=build /app/publish .

# No corre como root.
USER $APP_UID

# Puerto oficial de Urgencias según CONTRATO-HOSPITAL.md (HTTP, sin redirección a HTTPS).
ENV ASPNETCORE_URLS=http://+:5111 \
    ASPNETCORE_ENVIRONMENT=Production \
    DataProtection__RutaLlaves=/app/llaves
EXPOSE 5111

ENTRYPOINT ["dotnet", "Urgencias.Web.dll"]
