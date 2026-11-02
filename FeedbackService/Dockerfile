FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["FeedbackService/FeedbackService.csproj", "FeedbackService/"]
COPY ["ReadyRoam.Common/ReadyRoam.Common.csproj", "ReadyRoam.Common/"]
RUN dotnet restore "FeedbackService/FeedbackService.csproj"

COPY . .
WORKDIR "/src/FeedbackService"
RUN dotnet build "FeedbackService.csproj" -c Release -o /app/build
RUN dotnet publish "FeedbackService.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FeedbackService.dll"]
