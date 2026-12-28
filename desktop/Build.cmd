@echo off
setlocal
set "SWARM_FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "SWARM_EXE=MergeBees.exe"
set "SWARM_PREVIEW="
if /I "%~2"=="preview" set "SWARM_PREVIEW=/define:SWARM_PREVIEW test\MotionPreview.cs"
if not "%~1"=="" set "SWARM_EXE=%~1"
if not exist "%SWARM_FX%\csc.exe" (
  echo The Windows .NET Framework C# compiler is unavailable.
  exit /b 1
)
pushd "%~dp0.."
"%SWARM_FX%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:"%SWARM_EXE%" /win32icon:desktop\Swarm.ico /reference:System.Security.dll /resource:desktop\icons\codex-color.png,Swarm.codex.png /resource:desktop\icons\openai.png,Swarm.openai.png /resource:desktop\icons\claude-color.png,Swarm.claude.png /resource:desktop\icons\trae-color.png,Swarm.trae.png /resource:desktop\icons\cursor.png,Swarm.cursor.png /resource:desktop\icons\deepseek-color.png,Swarm.deepseek.png /resource:desktop\icons\antigravity-color.png,Swarm.antigravity.png ^
  /reference:"%SWARM_FX%\System.Xaml.dll" /reference:"%SWARM_FX%\System.Net.Http.dll" /reference:"%SWARM_FX%\System.Web.Extensions.dll" /reference:"%SWARM_FX%\System.IO.Compression.dll" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ^
  /reference:"%SWARM_FX%\WPF\WindowsBase.dll" /reference:"%SWARM_FX%\WPF\PresentationCore.dll" /reference:"%SWARM_FX%\WPF\PresentationFramework.dll" ^
  %SWARM_PREVIEW% desktop\Program.cs desktop\Runtime.cs desktop\Palette.cs desktop\Board.cs desktop\Workspace.cs desktop\Dashboard.cs desktop\Appearance.cs desktop\Studio.cs desktop\Shell.cs desktop\Compose.cs desktop\Hive.cs desktop\Meadow.cs desktop\Profiles.cs desktop\Dispatch.cs desktop\FolderPicker.cs desktop\Route.cs desktop\Glass.cs desktop\Providers.cs
set "SWARM_BUILD_RESULT=%errorlevel%"
popd
exit /b %SWARM_BUILD_RESULT%
