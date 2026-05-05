@echo off
set APP=E:\proect\PropresenterNext\dist\PropresenterNext.exe
if exist "%APP%" (
  "%APP%"
) else (
  set DOTNET_CLI_HOME=E:\proect\Propresenter\.dotnet-home
  set NUGET_PACKAGES=E:\proect\Propresenter\.nuget\packages
  "E:\proect\Propresenter\.dotnet\dotnet.exe" run --project "E:\proect\PropresenterNext\PropresenterNext.csproj"
)
