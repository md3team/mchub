FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY MChub.Server.csproj ./
RUN dotnet restore MChub.Server.csproj
COPY . .
RUN dotnet publish MChub.Server.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:5080
EXPOSE 5080
ENTRYPOINT ["dotnet", "MChub.Server.dll"]
