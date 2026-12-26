@echo off
setlocal
pushd "%~dp0"
set "fx=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist out mkdir out
"%fx%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /warnaserror+ /codepage:65001 /main:RouteCanvas.Program /win32icon:src\mark.ico /win32manifest:src\app.manifest /resource:src\adapter.py,RouteCanvas.adapter.py /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Runtime.Serialization.dll /r:System.Xml.dll /r:System.Xaml.dll /r:"%fx%\WPF\PresentationCore.dll" /r:"%fx%\WPF\PresentationFramework.dll" /r:"%fx%\WPF\WindowsBase.dll" /out:out\RouteCanvas.exe src\*.cs
set "code=%ERRORLEVEL%"
popd
exit /b %code%
