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

rem Decode piano.wav / flute.wav -> mono reference tones (--if-stale skips when fresh).
where python >nul 2>&1
if not errorlevel 1 (
  python -c "import sys; sys.exit(0 if sys.version_info >= (3, 6) else 1)" >nul 2>&1
  if not errorlevel 1 (
    echo Checking piano base tone ...
    python tools\decode_piano.py --if-stale
    if errorlevel 1 (
      echo [Error] Piano base tone decode failed!
      exit /b 1
    )
    echo Checking flute base tone ...
    python tools\decode_flute.py --if-stale
    if errorlevel 1 (
      echo [Error] Flute base tone decode failed!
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
  /resource:assets\music\piano_base.wav,piano_base.wav ^
  /resource:assets\music\flute_base.wav,flute_base.wav ^
  src\*.cs

if errorlevel 1 (
    echo [Error] Build failed!
    exit /b 1
)

echo [Success] Built StardewPet.exe!
