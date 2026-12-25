@echo off
setlocal
cd /d "%~dp0"

set VERSION=0.38.4

rem Uygulama basligindaki ve updater'in karsilastirdigi assembly surumunu release surumuyle eslestir.
findstr /C:"AssemblyVersion" src\Program.cs | find "%VERSION%" >nul
if errorlevel 1 (
  echo HATA: Program.cs AssemblyVersion build surumuyle ayni olmali. Beklenen: %VERSION%
  exit /b 1
)
findstr /C:"AssemblyFileVersion" src\Program.cs | find "%VERSION%" >nul
if errorlevel 1 (
  echo HATA: Program.cs AssemblyFileVersion build surumuyle ayni olmali. Beklenen: %VERSION%
  exit /b 1
)
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo HATA: .NET Framework C# derleyicisi bulunamadi.
  exit /b 1
)

if not exist dist mkdir dist

rem Exe dosya simgesi: assets\ModbusScan.ico (tools\MakeIcon.ps1 uretir, depoda durur).
set ICON=assets\ModbusScan.ico
set ICONFLAG=
if not exist "%ICON%" (
  echo Simge yok: tools\MakeIcon.ps1 ile uretiliyor...
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\MakeIcon.ps1
)
if exist "%ICON%" (set ICONFLAG=/win32icon:%ICON%) else (echo UYARI: simge uretilemedi, varsayilan ikonla derleniyor.)

echo [1/4] ModbusScan.exe derleniyor...
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu %ICONFLAG% ^
  /reference:System.dll /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  /reference:ExternalLibs\NLog.dll /resource:ExternalLibs\NLog.dll,NLog.dll ^
  /out:dist\ModbusScan.exe ^
  src\ModbusTcp.cs src\ModbusRtu.cs src\Updater.cs src\ModbusFeatures.cs ^
  src\FrameMonitorForm.cs src\AdvancedWriteDialog.cs src\AutoPollForm.cs src\ProfilesDialog.cs ^
  src\TcpScanDialog.cs src\ModbusSlaveSimulator.cs src\SlaveSimulatorForm.cs ^
  src\UiTheme.cs src\UiText.cs src\UiLanguage.cs src\MultiDeviceMonitor.cs src\MultiDeviceForm.cs ^
  src\WriteDialog.cs src\MainForm.cs src\Program.cs ^
  src\BacNetIpClient.cs src\BacNetNodeDialog.cs src\NLogBootstrap.cs src\BacNetConnectionDialog.cs src\BacNetUiTheme.cs src\BacNetDeviceBrowserForm.cs src\BacNetObjectPropertiesForm.cs src\CommissioningRecord.cs ^
  src\BACnet\BacNetDevice.cs src\BACnet\BacNetEnums.cs src\BACnet\BacNetListener.cs src\BACnet\BacNetResponse.cs src\BACnet\BacNetServices.cs src\BACnet\ByteConverter.cs ^
  src\BACnet\Network\BacNetIpNetwork.cs src\BACnet\Network\IBacNetNetwork.cs ^
  src\BACnet\NPDU\BacNetIpNpdu.cs src\BACnet\NPDU\IBacNetNpdu.cs ^
  src\BACnet\APDU\ConfirmedRequest.cs src\BACnet\APDU\IBacNetApdu.cs src\BACnet\APDU\UnconfirmedRequest.cs ^
  src\BACnet\Services\Acknowledgement\AckServices.cs src\BACnet\Services\Acknowledgement\ErrorAck.cs src\BACnet\Services\Acknowledgement\ReadPropertyAck.cs src\BACnet\Services\Acknowledgement\ReadPropertyMultipleAck.cs src\BACnet\Services\Acknowledgement\SegmentAck.cs src\BACnet\Services\Acknowledgement\SimpleAck.cs ^
  src\BACnet\Services\Confirmed\ConfirmedServices.cs src\BACnet\Services\Confirmed\CreateObject.cs src\BACnet\Services\Confirmed\DeleteObject.cs src\BACnet\Services\Confirmed\ReadProperty.cs src\BACnet\Services\Confirmed\ReadPropertyMultiple.cs src\BACnet\Services\Confirmed\SubscribeCOV.cs src\BACnet\Services\Confirmed\WriteProperty.cs ^
  src\BACnet\Services\IBacNetService.cs ^
  src\BACnet\Services\Unconfirmed\UnconfirmedCOVnotification.cs src\BACnet\Services\Unconfirmed\UnconfirmedEventNotification.cs src\BACnet\Services\Unconfirmed\IAm.cs src\BACnet\Services\Unconfirmed\UnconfirmedServices.cs src\BACnet\Services\Unconfirmed\WhoIs.cs ^
  src\BACnet\Types\BacNetAddress.cs src\BACnet\Types\BacNetBool.cs src\BACnet\Types\BacNetDouble.cs src\BACnet\Types\BacNetEnumeration.cs src\BACnet\Types\BacNetInt.cs src\BACnet\Types\BacNetObject.cs src\BACnet\Types\BacNetObjectPropertyRef.cs src\BACnet\Types\BacNetProperty.cs src\BACnet\Types\BacNetRawMessage.cs src\BACnet\Types\BacNetReal.cs src\BACnet\Types\BacNetRemoteDevice.cs src\BACnet\Types\BacNetString.cs src\BACnet\Types\BacNetTag.cs src\BACnet\Types\BacNetTime.cs src\BACnet\Types\BacNetTimeStamp.cs src\BACnet\Types\BacNetUInt.cs src\BACnet\Types\BacNetWeeklySchedule.cs ^
  src\BACnet\ArrayExtensions.cs
if errorlevel 1 exit /b 1

echo [2/4] SelfTest.exe (Modbus kendi kendine test) derleniyor...
"%CSC%" /nologo /target:exe /optimize+ ^
  /reference:System.dll /reference:System.Management.dll ^
  /out:dist\SelfTest.exe ^
  src\ModbusTcp.cs src\ModbusRtu.cs src\Updater.cs src\ModbusFeatures.cs src\ModbusSlaveSimulator.cs src\UiText.cs src\MultiDeviceMonitor.cs tools\SelfTest.cs
if errorlevel 1 exit /b 1

echo [3/4] BacNetSelfTest.exe (BACnet/IP protokol testleri) derleniyor...
"%CSC%" /nologo /target:exe /optimize+ ^
  /reference:System.dll /reference:ExternalLibs\NLog.dll /resource:ExternalLibs\NLog.dll,NLog.dll ^
  /out:dist\BacNetSelfTest.exe ^
  src\BacNetIpClient.cs src\NLogBootstrap.cs ^
  src\BACnet\BacNetDevice.cs src\BACnet\BacNetEnums.cs src\BACnet\BacNetListener.cs src\BACnet\BacNetResponse.cs src\BACnet\BacNetServices.cs src\BACnet\ByteConverter.cs ^
  src\BACnet\Network\BacNetIpNetwork.cs src\BACnet\Network\IBacNetNetwork.cs ^
  src\BACnet\NPDU\BacNetIpNpdu.cs src\BACnet\NPDU\IBacNetNpdu.cs ^
  src\BACnet\APDU\ConfirmedRequest.cs src\BACnet\APDU\IBacNetApdu.cs src\BACnet\APDU\UnconfirmedRequest.cs ^
  src\BACnet\Services\Acknowledgement\AckServices.cs src\BACnet\Services\Acknowledgement\ErrorAck.cs src\BACnet\Services\Acknowledgement\ReadPropertyAck.cs src\BACnet\Services\Acknowledgement\ReadPropertyMultipleAck.cs src\BACnet\Services\Acknowledgement\SegmentAck.cs src\BACnet\Services\Acknowledgement\SimpleAck.cs ^
  src\BACnet\Services\Confirmed\ConfirmedServices.cs src\BACnet\Services\Confirmed\CreateObject.cs src\BACnet\Services\Confirmed\DeleteObject.cs src\BACnet\Services\Confirmed\ReadProperty.cs src\BACnet\Services\Confirmed\ReadPropertyMultiple.cs src\BACnet\Services\Confirmed\SubscribeCOV.cs src\BACnet\Services\Confirmed\WriteProperty.cs ^
  src\BACnet\Services\IBacNetService.cs ^
  src\BACnet\Services\Unconfirmed\UnconfirmedCOVnotification.cs src\BACnet\Services\Unconfirmed\UnconfirmedEventNotification.cs src\BACnet\Services\Unconfirmed\IAm.cs src\BACnet\Services\Unconfirmed\UnconfirmedServices.cs src\BACnet\Services\Unconfirmed\WhoIs.cs ^
  src\BACnet\Types\BacNetAddress.cs src\BACnet\Types\BacNetBool.cs src\BACnet\Types\BacNetDouble.cs src\BACnet\Types\BacNetEnumeration.cs src\BACnet\Types\BacNetInt.cs src\BACnet\Types\BacNetObject.cs src\BACnet\Types\BacNetObjectPropertyRef.cs src\BACnet\Types\BacNetProperty.cs src\BACnet\Types\BacNetRawMessage.cs src\BACnet\Types\BacNetReal.cs src\BACnet\Types\BacNetRemoteDevice.cs src\BACnet\Types\BacNetString.cs src\BACnet\Types\BacNetTag.cs src\BACnet\Types\BacNetTime.cs src\BACnet\Types\BacNetTimeStamp.cs src\BACnet\Types\BacNetUInt.cs src\BACnet\Types\BacNetWeeklySchedule.cs ^
  src\BACnet\ArrayExtensions.cs tools\BacNetSelfTest.cs
if errorlevel 1 exit /b 1

echo [4/4] Probe.exe (test araci) derleniyor...
"%CSC%" /nologo /target:exe /optimize+ ^
  /reference:System.dll /reference:System.Management.dll ^
  /out:dist\Probe.exe ^
  src\ModbusTcp.cs src\ModbusRtu.cs tools\Probe.cs
if errorlevel 1 exit /b 1

echo Bitti: dist\ModbusScan.exe
endlocal
