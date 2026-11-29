@echo off
chcp 65001 >nul
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo [Error] .NET Framework 4.0 csc.exe not found at %CSC%
    exit /b 1
)

echo Compiling StardewPet.exe ...
"%CSC%" /nologo /target:winexe /optimize+ /out:StardewPet.exe ^
  /win32icon:assets\food\Starfruit.ico ^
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
  src\*.cs

if errorlevel 1 (
    echo [Error] Build failed!
    exit /b 1
)

echo [Success] Built StardewPet.exe!
