FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Optika/Optika.csproj Optika/
RUN dotnet restore Optika/Optika.csproj

COPY Optika/ Optika/
RUN dotnet publish Optika/Optika.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

# Uploadovane slike moraju biti upisive u kontejneru.
RUN mkdir -p /app/wwwroot/slike && chmod -R 777 /app/wwwroot/slike

ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    Admin__Email=admin@vizija.ba

EXPOSE 8080
ENTRYPOINT ["dotnet", "Optika.dll"]
