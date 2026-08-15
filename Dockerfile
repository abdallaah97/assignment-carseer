FROM node:22-alpine AS client-build
WORKDIR /app
COPY client/package.json client/package-lock.json ./
RUN npm ci
COPY client/ .
ARG CLIENT_CONFIG=development
RUN npx ng build --configuration $CLIENT_CONFIG

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src
COPY Carseer.slnx .
COPY src/Carseer.Domain/Carseer.Domain.csproj src/Carseer.Domain/
COPY src/Carseer.Application/Carseer.Application.csproj src/Carseer.Application/
COPY src/Carseer.Infrastructure/Carseer.Infrastructure.csproj src/Carseer.Infrastructure/
COPY src/Carseer.Api/Carseer.Api.csproj src/Carseer.Api/
RUN dotnet restore src/Carseer.Api/Carseer.Api.csproj
COPY src/ src/
RUN dotnet publish src/Carseer.Api/Carseer.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ARG ASPNET_ENV=Development
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=$ASPNET_ENV
EXPOSE 8080
COPY --from=backend-build /app/publish .
COPY --from=client-build /app/dist/client/browser ./wwwroot
ENTRYPOINT ["dotnet", "Carseer.Api.dll"]
