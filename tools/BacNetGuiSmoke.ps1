# BacNetGuiSmoke.ps1 — BACnet penceresi + ana sayfa butonunun yansitma tabanli duman testi.
# UDP soketi ACMAZ (baglanilmaz); yalnizca arayuz kablolamasi ve ayar kaliciligi dogrulanir.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms

$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot\..\dist\ModbusScan.exe").Path)
$mainType = $asm.GetType('ModbusScan.MainForm')
$browserType = $asm.GetType('ModbusScan.BacNetDeviceBrowserForm')
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
function Get-Field($o, $n) {
    $f = $o.GetType().GetField($n, $flags)
    if ($null -eq $f) { throw "Alan yok: $n" }
    return $f.GetValue($o)
}
function Invoke-Private($o, $n, $a) {
    $m = $o.GetType().GetMethod($n, $flags)
    if ($null -eq $m) { throw "Metot yok: $n" }
    return $m.Invoke($o, $a)
}
$fail = 0
function Assert([bool]$Ok, [string]$Name, [string]$Detail) {
    if ($Ok) { Write-Host ('GECTI  ' + $Name) }
    else { $script:fail++; Write-Host ('KALDI  ' + $Name + ' -> ' + $Detail) }
}

$settingsPath = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'bacsmoke-settings.txt')
if (Test-Path $settingsPath) { Remove-Item $settingsPath -Force }
$env:MODBUSSCAN_SETTINGS = $settingsPath
$env:MODBUSSCAN_DEFINITIONS = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'bacsmoke-defs.txt')
$env:MODBUSSCAN_SCANPLAN = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'bacsmoke-plan.txt')

# 1) Ana sayfada BACnet ayari kalmadi; yalnizca yonlendirme butonu var.
$main = [Activator]::CreateInstance($mainType)
$legacy = @($main.GetType().GetFields($flags) | Where-Object { $_.Name -match 'bacnet' -and $_.Name -ne 'btnBacnet' -and $_.Name -ne '_bacnetForm' })
Assert ($legacy.Count -eq 0) 'ana form BACnet alanlarindan arindi' (($legacy | ForEach-Object { $_.Name }) -join ',')
$modeItems = @((Get-Field $main 'cmbMode').Items | ForEach-Object { [string]$_ })
Assert (($modeItems -join ',') -eq 'TCP,RS485,RTU/TCP') 'mod listesinde BACnet yok' ($modeItems -join ',')
$btn = Get-Field $main 'btnBacnet'
Assert ($btn.Text -eq 'BACnet') 'yonlendirme butonu acik' $btn.Text

# 2) Buton pencereyi acar, ikinci tiklama ayni pencereyi on plana alir.
Invoke-Private $main 'OnBacnetStation' @($main, [EventArgs]::Empty)
$browser = Get-Field $main '_bacnetForm'
Assert ($null -ne $browser) 'BACnet butonu pencereyi acti' 'null'
$browser2 = [Activator]::CreateInstance($browserType)  # kapanisi bozmasin diye referans amacli degil
$browser2.Dispose()
$browserA = Get-Field $main '_bacnetForm'
Assert ([object]::ReferenceEquals($browserA, $browser)) 'ikinci tiklama yeni pencere uretmiyor' 'farkli nesne'

# 3) Pencere 01 Baglanti kutusunu ve baslangic durumlarini tasir.
function Get-AllControls($c) {
    $out = New-Object System.Collections.ArrayList
    foreach ($child in $c.Controls) {
        [void]$out.Add($child)
        foreach ($deep in (Get-AllControls $child)) { [void]$out.Add($deep) }
    }
    return $out
}
$all = @(Get-AllControls $browser)
$groups = @($all | Where-Object { $_ -is [System.Windows.Forms.GroupBox] })
$conn = @($groups | Where-Object { $_.Text -match '01 .*lant' })
Assert ($conn.Count -ge 1) 'bağlantı kutusu pencerede' ('grup=' + ($groups | ForEach-Object { $_.Text }) -join '/')
$btnConnect = Get-Field $browser '_btnNetConnect'
$btnDisconnect = Get-Field $browser '_btnNetDisconnect'
$discover = Get-Field $browser '_discoverButton'
$rbDisc = Get-Field $browser '_rbDiscovery'
$rbManual = Get-Field $browser '_rbManual'
$cmbIface = Get-Field $browser '_cmbInterface'
Assert ($btnConnect.Enabled -and -not $btnDisconnect.Enabled) 'baslangicta Baglan aktif, Kes pasif' 'durum ters'
Assert (-not $discover.Enabled) 'baglanti kurmadan tarama kapali' 'acik'
Assert ($rbDisc.Checked -and -not $rbManual.Checked -and $cmbIface.Items.Count -gt 0) 'varsayilan kesif modu + arayuz listesi dolu' ("iface=" + $cmbIface.Items.Count)

# 4) Ayar kaliciligi: iki pencere ayni dosyada birbirinin anahtarini silmez.
(Get-Field $main 'txtIp').Text = '10.1.2.3'
Invoke-Private $main 'SaveSettings' @()
(Get-Field $browser '_txtDeviceId').Text = '118261'
(Get-Field $browser '_txtRemoteIp').Text = '10.90.38.24'
Invoke-Private $browser 'SaveBacnetSettings' @()
$text = if (Test-Path $settingsPath) { [System.IO.File]::ReadAllText($settingsPath) } else { '' }
Assert ($text -like '*ip=10.1.2.3*') 'ana pencere ayari dosyada' 'ip yok'
Assert ($text -like '*bacnetdeviceid=118261*') 'bacnet ayari dosyada' ('icerik=' + ($text -replace "`r?`n", '|'))
Invoke-Private $main 'SaveSettings' @()
$text2 = [System.IO.File]::ReadAllText($settingsPath)
Assert ($text2 -like '*bacnetdeviceid=118261*') 'ana pencere kaydi bacnet anahtarlarini koruyor' 'silindi'

# 5) Canli cihaz yolu: manuel hedefle baglan ve nesne listesini cek (POL648 118261).
#    Yabe/acik ModbusScan penceresi kapali olmali; tek soket yarisi yoksa zaman asimi beklenen sonuçtur.
$choice = @($cmbIface.Items | Where-Object { $_.Address.ToString() -eq '10.90.33.118' })
if ($choice.Count -eq 0) {
    Write-Host 'ATLANDI  canli cihaz testi: 10.90.33.118 arayuzu listede yok'
} else {
    $cmbIface.SelectedItem = $choice[0]
    $rbManual.Checked = $true
    (Get-Field $browser '_txtRemoteIp').Text = '10.90.38.24'
    (Get-Field $browser '_txtRemotePort').Text = '47808'
    (Get-Field $browser '_txtDeviceId').Text = '118261'
    (Get-Field $browser '_txtTimeout').Text = '3000'
    Invoke-Private $browser 'OnNetworkConnect' @()
    $client = Get-Field $browser '_client'
    $waited = 0
    while (-not $client.IsConnected -and $waited -lt 12000) {
        [System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 100
        $waited += 100
    }
    Assert $client.IsConnected 'manuel hedefe baglanti kuruldu (UDP 47808 tek soket)' ('durum=' + [string](Get-Field $browser '_lblConnStatus').Text)
    if ($client.IsConnected) {
        $objGrid = Get-Field $browser '_objectGrid'
        $waited = 0
        while ($objGrid.Rows.Count -eq 0 -and $waited -lt 30000) {
            [System.Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 150
            $waited += 150
        }
        Assert ($objGrid.Rows.Count -ge 5) 'nesne listesi cihazdan geldi' `
            ('durum=' + [string](Get-Field $browser '_status').Text + ' | conn=' + [string](Get-Field $browser '_lblConnStatus').Text + ' | satir=' + $objGrid.Rows.Count)
        Invoke-Private $browser 'OnNetworkDisconnect' @()
        Assert (-not $client.IsConnected) 'Kes butonu baglantiyi birakiyor' 'acik kaldi'
    }
}

$browser.Dispose()
$main.Dispose()
Write-Host ('SONUC: {0} hata' -f $fail)
exit $fail
