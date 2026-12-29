FROM node:24-alpine AS frontend
WORKDIR /src
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY backend/Directory.Build.props backend/.editorconfig ./
COPY backend/FinanceManager/FinanceManager.csproj FinanceManager/
RUN dotnet restore FinanceManager
COPY backend/FinanceManager/ FinanceManager/
RUN dotnet publish FinanceManager --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /src/dist ./wwwroot
USER $APP_UID
ENTRYPOINT ["dotnet", "FinanceManager.dll"]
