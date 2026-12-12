FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY erp-ims.sln ./
COPY IMS.Web/IMS.Web.csproj IMS.Web/
COPY IMS.DAL/IMS.DAL.csproj IMS.DAL/
COPY IMS.Models/IMS.Models.csproj IMS.Models/
COPY IMS.Helpers/IMS.Helpers.csproj IMS.Helpers/
COPY IMS.Services/IMS.Services.csproj IMS.Services/
RUN dotnet restore IMS.Web/IMS.Web.csproj

COPY . ./
RUN dotnet publish VIMS.Web/VIMS.Web.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish ./

EXPOSE 8080

ENTRYPOINT ["dotnet", "VIMS.Web.dll"]
