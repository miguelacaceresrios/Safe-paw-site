FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/SafePaw.Core/SafePaw.Core.csproj src/SafePaw.Core/
COPY src/SafePaw.Web/SafePaw.Web.csproj src/SafePaw.Web/
RUN dotnet restore src/SafePaw.Web
COPY src src
RUN dotnet publish src/SafePaw.Web -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN mkdir /keys && chown $APP_UID /keys
COPY --from=build /app .
ENV DataProtection__KeysPath=/keys
VOLUME /keys
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "SafePaw.Web.dll"]
