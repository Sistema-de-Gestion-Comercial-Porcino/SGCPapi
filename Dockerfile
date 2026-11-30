# 30-11-2026 · Imagen de la API para publicarla (versión en línea).
# Dos etapas: se compila con el SDK y se corre solo con el runtime (más chica, sin compilador).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilar
WORKDIR /fuente
COPY global.json ./
COPY .config/ .config/
RUN dotnet tool restore
COPY src/SGCP.Api/SGCP.Api.csproj src/SGCP.Api/
RUN dotnet restore src/SGCP.Api/SGCP.Api.csproj
COPY src/ src/
RUN dotnet publish src/SGCP.Api/SGCP.Api.csproj -c Release -o /publicado --no-restore
# Las migraciones de MySQL empaquetadas en un ejecutable: la API no las aplica sola al arrancar,
# así que se corren una vez por despliegue con: ./migrar --connection "<cadena>"
RUN dotnet ef migrations bundle --project src/SGCP.Api/SGCP.Api.csproj --context SgcpContext \
      --self-contained -r linux-x64 -o /publicado/migrar --force

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compilar /publicado .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
# Usuario sin privilegios (ya viene en la imagen): un contenedor root deja archivos que nadie más puede leer.
USER app
ENTRYPOINT ["dotnet", "SGCP.Api.dll"]
