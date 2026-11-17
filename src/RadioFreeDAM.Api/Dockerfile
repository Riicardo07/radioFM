# API de RadioFreeDAM en un contenedor (para desplegarla en cualquier servidor o en la nube).
#   docker build -t radiofreedam-api -f src/RadioFreeDAM.Api/Dockerfile .
#   docker run -p 5080:5080 -e Jwt__Key="<clave aleatoria de 64 caracteres>" radiofreedam-api
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/RadioFreeDAM.Api/RadioFreeDAM.Api.csproj src/RadioFreeDAM.Api/
RUN dotnet restore src/RadioFreeDAM.Api/RadioFreeDAM.Api.csproj
COPY src/RadioFreeDAM.Api/ src/RadioFreeDAM.Api/
RUN dotnet publish src/RadioFreeDAM.Api/RadioFreeDAM.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Seguridad: la API no se ejecuta como root dentro del contenedor.
RUN mkdir -p /app/cache /data && chown -R app:app /app/cache /data
USER app
ENV ASPNETCORE_ENVIRONMENT=Production \
    Urls=http://0.0.0.0:5080 \
    ConnectionStrings__Default="Data Source=/data/radiofreedam.db" \
    Discovery__Enabled=false
VOLUME ["/data"]
EXPOSE 5080
ENTRYPOINT ["dotnet", "RadioFreeDAM.Api.dll"]
