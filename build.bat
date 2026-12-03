@echo off
chcp 65001 >nul
setlocal

rem csc.exe: prefer the 64-bit Framework, fall back to the 32-bit one so the
rem build also works on 32-bit Windows (the old script hard-coded Framework64).
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [Error] .NET Framework 4.0 csc.exe not found (looked in Framework64 and Framework^).
    exit /b 1
)

echo Compiling StardewPet.exe ...

rem Regenerate + validate the PCM voice clips when Python is available.
rem --if-stale: skip the slow pure-Python decode unless a source WAV, the decoder
rem script or an output changed. Without Python the checked-in
rem assets\sing\pcm\*.wav are embedded as-is.
where python >nul 2>&1
if not errorlevel 1 (
  rem Guard against the Windows Store python stub, which cannot run scripts.
  python -c "import sys; sys.exit(0 if sys.version_info >= (3, 6) else 1)" >nul 2>&1
  if not errorlevel 1 (
    echo Checking PCM voice clips ...
    python tools\decode_sing.py --if-stale
    if errorlevel 1 (
      echo [Error] Voice clip decode failed!
      exit /b 1
    )
  )
)

"%CSC%" /nologo /target:winexe /optimize+ /out:StardewPet.exe ^
  /win32icon:assets\food\Starfruit.ico ^
  /win32manifest:src\StardewPet.manifest ^
  /reference:System.dll ^
  /reference:System.Drawing.dll ^
  /reference:System.Windows.Forms.dll ^
  /resource:assets\white_chicken.png,white_chicken.png ^
  /resource:"assets\Blue Chicken.png","Blue Chicken.png" ^
  /resource:"assets\Golden Chicken.png","Golden Chicken.png" ^
  /resource:"assets\Void Chicken.png","Void Chicken.png" ^
  /resource:assets\Duck.png,Duck.png ^
  /resource:assets\Rabbit.png,Rabbit.png ^
  /resource:assets\Goat.png,Goat.png ^
  /resource:assets\Sheep.png,Sheep.png ^
  /resource:"assets\White Cow.png","White Cow.png" ^
  /resource:assets\Ostrich.png,Ostrich.png ^
  /resource:assets\cat2.png,cat2.png ^
  /resource:assets\dog3.png,dog3.png ^
  /resource:assets\characters\Sebastian.png,Sebastian.png ^
  /resource:assets\characters\Emily.png,Emily.png ^
  /resource:assets\characters\Abigail.png,Abigail.png ^
  /resource:assets\characters\Haley.png,Haley.png ^
  /resource:assets\characters\Penny.png,Penny.png ^
  /resource:assets\furnace\furnace.png,furnace.png ^
  /resource:assets\food\Broccoli.png,Broccoli.png ^
  /resource:assets\food\Carrot.png,Carrot.png ^
  /resource:assets\food\Corn.png,Corn.png ^
  /resource:assets\food\Hot_Pepper.png,Hot_Pepper.png ^
  /resource:assets\food\Parsnip.png,Parsnip.png ^
  /resource:assets\food\Starfruit.png,Starfruit.png ^
  /resource:assets\food\Starfruit.ico,Starfruit.ico ^
  /resource:assets\food\Strawberry.png,Strawberry.png ^
  /resource:assets\food\Wheat.png,Wheat.png ^
  /resource:assets\food\Giant_Cauliflower.png,Giant_Cauliflower.png ^
  /resource:assets\food\Giant_Melon.png,Giant_Melon.png ^
  /resource:assets\food\Giant_Powdermelon.png,Giant_Powdermelon.png ^
  /resource:assets\food\Giant_Pumpkin.png,Giant_Pumpkin.png ^
  /resource:assets\food\Giant_Qi_Fruit.png,Giant_Qi_Fruit.png ^
  /resource:assets\sing\pcm\cluck_0.wav,sing_cluck_0.wav ^
  /resource:assets\sing\pcm\cluck_1.wav,sing_cluck_1.wav ^
  /resource:assets\sing\pcm\cluck_2.wav,sing_cluck_2.wav ^
  /resource:assets\sing\pcm\duck.wav,sing_duck.wav ^
  /resource:assets\sing\pcm\goat_0.wav,sing_goat_0.wav ^
  /resource:assets\sing\pcm\goat_1.wav,sing_goat_1.wav ^
  /resource:assets\sing\pcm\cow_0.wav,sing_cow_0.wav ^
  /resource:assets\sing\pcm\cow_1.wav,sing_cow_1.wav ^
  /resource:assets\sing\pcm\cow_2.wav,sing_cow_2.wav ^
  /resource:assets\sing\pcm\cat_0.wav,sing_cat_0.wav ^
  /resource:assets\sing\pcm\cat_1.wav,sing_cat_1.wav ^
  /resource:assets\sing\pcm\dog_bark.wav,sing_dog_bark.wav ^
  /resource:assets\sing\pcm\dog_pant.wav,sing_dog_pant.wav ^
  /resource:assets\sing\pcm\human_eat.wav,sing_human_eat.wav ^
  /resource:assets\music\note_00_m48_C3.wav,music_00.wav ^
  /resource:"assets\music\note_01_m49_C#3.wav",music_01.wav ^
  /resource:assets\music\note_02_m50_D3.wav,music_02.wav ^
  /resource:"assets\music\note_03_m51_D#3.wav",music_03.wav ^
  /resource:assets\music\note_04_m52_E3.wav,music_04.wav ^
  /resource:assets\music\note_05_m53_F3.wav,music_05.wav ^
  /resource:"assets\music\note_06_m54_F#3.wav",music_06.wav ^
  /resource:assets\music\note_07_m55_G3.wav,music_07.wav ^
  /resource:"assets\music\note_08_m56_G#3.wav",music_08.wav ^
  /resource:assets\music\note_09_m57_A3.wav,music_09.wav ^
  /resource:"assets\music\note_10_m58_A#3.wav",music_10.wav ^
  /resource:assets\music\note_11_m59_B3.wav,music_11.wav ^
  /resource:assets\music\note_12_m60_C4.wav,music_12.wav ^
  /resource:"assets\music\note_13_m61_C#4.wav",music_13.wav ^
  /resource:assets\music\note_14_m62_D4.wav,music_14.wav ^
  /resource:"assets\music\note_15_m63_D#4.wav",music_15.wav ^
  /resource:assets\music\note_16_m64_E4.wav,music_16.wav ^
  /resource:assets\music\note_17_m65_F4.wav,music_17.wav ^
  /resource:"assets\music\note_18_m66_F#4.wav",music_18.wav ^
  /resource:assets\music\note_19_m67_G4.wav,music_19.wav ^
  /resource:"assets\music\note_20_m68_G#4.wav",music_20.wav ^
  /resource:assets\music\note_21_m69_A4.wav,music_21.wav ^
  /resource:"assets\music\note_22_m70_A#4.wav",music_22.wav ^
  /resource:assets\music\note_23_m71_B4.wav,music_23.wav ^
  /resource:assets\music\note_24_m72_C5.wav,music_24.wav ^
  src\*.cs

if errorlevel 1 (
    echo [Error] Build failed!
    exit /b 1
)

echo [Success] Built StardewPet.exe!
