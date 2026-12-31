@echo off
for %%d in (C D E F G H I J K L M N O P Q R S T U V W Y Z) do (
    if exist "%%d:\MyTools\Tools-LKPCGS-PE.exe" (
        start "" "%%d:\MyTools\Tools-LKPCGS-PE.exe"
        exit /b 0
    )
)
echo Khong tim thay MyTools\Tools-LKPCGS-PE.exe tren bat ky o dia nao!
pause
