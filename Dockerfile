FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY server/ ./
RUN dotnet publish RustToolServer.csproj -c Release -o /publish
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /publish/ ./
COPY site/ ./site/
ENV RT_HOME=/app
RUN mkdir /app/private && chown app:app /app/private
USER app
ENTRYPOINT ["dotnet","RustToolServer.dll"]
