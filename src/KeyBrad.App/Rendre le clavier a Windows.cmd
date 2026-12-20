@echo off
chcp 65001 >nul
echo Les claviers réservés à KeyBrad vont redevenir des claviers normaux pour Windows.
echo Windows va demander votre accord.
echo.
echo The keyboards reserved for KeyBrad will become normal Windows keyboards again.
echo Windows will ask for your permission.
powershell -NoProfile -Command "Start-Process -FilePath '%~dp0KeyBrad.Pilote.exe' -ArgumentList 'rendre','--pause' -Verb RunAs"
