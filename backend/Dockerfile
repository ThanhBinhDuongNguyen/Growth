FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Growth.Api/Growth.Api.csproj Growth.Api/
COPY Growth.Application/Growth.Application.csproj Growth.Application/
COPY Growth.Domain/Growth.Domain.csproj Growth.Domain/
COPY Growth.Infrastructure/Growth.Infrastructure.csproj Growth.Infrastructure/
RUN dotnet restore Growth.Api/Growth.Api.csproj
COPY . .
RUN dotnet publish Growth.Api/Growth.Api.csproj --no-restore -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 ConnectionStrings__GrowthDb="Data Source=/app/data/growth.db"
COPY --from=build /out ./
RUN mkdir -p /app/data && chown app:app /app/data
USER $APP_UID
ENV HOME=/app/data
EXPOSE 8080
ENTRYPOINT ["dotnet", "Growth.Api.dll"]
