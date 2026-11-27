Add-Type -AssemblyName System.Windows.Forms
foreach ($s in [System.Windows.Forms.Screen]::AllScreens) {
  Write-Output ($s.DeviceName + " " + $s.Bounds.Width + "x" + $s.Bounds.Height + " primary=" + $s.Primary)
}
