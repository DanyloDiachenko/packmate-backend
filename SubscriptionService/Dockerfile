FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["SubscriptionService/SubscriptionService.csproj", "SubscriptionService/"]
COPY ["ReadyRoam.Common/ReadyRoam.Common.csproj", "ReadyRoam.Common/"]
RUN dotnet restore "SubscriptionService/SubscriptionService.csproj"

COPY . .
WORKDIR "/src/SubscriptionService"
RUN dotnet build "SubscriptionService.csproj" -c Release -o /app/build
RUN dotnet publish "SubscriptionService.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "SubscriptionService.dll"]
