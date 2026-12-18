@echo off
rem Builds Swappr.exe with the C# compiler that ships with Windows (no installs needed).
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:Swappr.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll Swappr.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo Built Swappr.exe
