FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Optika/Optika.csproj Optika/
RUN dotnet restore Optika/Optika.csproj

COPY Optika/ Optika/
RUN dotnet publish Optika/Optika.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

# Podaci i uploadovane slike moraju biti upisivi i van kodnog direktorijuma.
RUN mkdir -p /data /app/wwwroot/slike && chmod -R 777 /data /app/wwwroot/slike

ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    ConnectionStrings__DefaultConnection="Data Source=/data/vizija.db" \
    DataProtection__KeysPath=/data/dpkeys \
    Admin__Email=admin@vizija.ba

EXPOSE 8080
ENTRYPOINT ["dotnet", "Optika.dll"]
