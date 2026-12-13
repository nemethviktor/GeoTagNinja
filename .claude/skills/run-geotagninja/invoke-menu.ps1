# Expands a menu of the GeoTagNinja process and invokes one item. Run it as its OWN process (driver.ps1 does): Invoke on an item
# that opens a modal window does not return until that window closes.
param([Parameter(Mandatory)][int]$ProcId, [Parameter(Mandatory)][string]$MenuId, [Parameter(Mandatory)][string]$ItemId)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [System.Windows.Automation.AutomationElement]
$root = $A::FromHandle((Get-Process -Id $ProcId).MainWindowHandle)
function ById($id) { $root.FindFirst('Descendants', (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id))) }
(ById $MenuId).GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
Start-Sleep -Seconds 1
(ById $ItemId).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
