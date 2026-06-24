$ruleName = "Pallas API"
$port = 5085

function New-PallasFirewallRule {
    New-NetFirewallRule `
        -DisplayName $ruleName `
        -Direction Inbound `
        -LocalPort $port `
        -Protocol TCP `
        -Action Allow `
        -Profile Private
}

function Enable-PallasFirewallRule {
    Set-NetFirewallRule -DisplayName $ruleName -Enabled True
    Write-Host "Pallas API firewall rule enabled for private networks on port $port." -ForegroundColor Red
}

function Disable-PallasFirewallRule {
    Set-NetFirewallRule -DisplayName $ruleName -Enabled False
    Write-Host "Pallas API firewall rule disabled." -ForegroundColor Green
}

function Get-PallasFirewallRuleStatus {
    $rule = Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue

    if ($null -eq $rule) {
        Write-Host "Firewall rule '$ruleName' was not found. Run New-PallasFirewallRule first." -ForegroundColor Yellow
        return
    }

    if ($rule.Enabled -eq "True") {
        Write-Host "Current status: port $port is open to private networks." -ForegroundColor Red
    } else {
        Write-Host "Current status: port $port is closed." -ForegroundColor Green
    }
}
