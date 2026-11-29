$ErrorActionPreference = 'Stop'
$tokens = $null
$errors = $null
$path = Join-Path $PSScriptRoot 'Set-LocalFinalizationCredential.ps1'
$ast = [Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'Script parse failed.' }
$definition = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Get-PlatformCredentialValidationFailure' }, $true)
if (-not $definition) { throw 'Validation function missing.' }
# Run only the pure validation body; never prompt, persist a credential or connect.
$validate = $definition.Body.GetScriptBlock()
$base = 'Host=ep-square-rain-b6i4dhum.c-2.sa-east-1.aws.neon.tech;Database=neondb;Username=rass_platform_admin_v1;Password=synthetic-only;SSL Mode=VerifyFull'
$placeholder = 'N' + [char]0x00C3 + 'O TEM SENHA'
$cases = @(
    @{ Input=$base; Expected=$null },
    @{ Input=$base.Replace('rass_platform_admin_v1','rass_app_runtime_v2'); Expected='INVALID_ROLE' },
    @{ Input=$base.Replace('rass_platform_admin_v1','neondb_owner'); Expected='INVALID_ROLE' },
    @{ Input=$base.Replace('Database=neondb','Database=other'); Expected='INVALID_DATABASE' },
    @{ Input=$base.Replace('b6i4dhum.c-2','b6i4dhum-pooler.c-2'); Expected='INVALID_HOST' },
    @{ Input=$base.Replace('Password=synthetic-only','Password='); Expected='PASSWORD_REQUIRED' },
    @{ Input=$base.Replace('Password=synthetic-only',''); Expected='PASSWORD_REQUIRED' },
    @{ Input=$base.Replace('synthetic-only',$placeholder); Expected='PASSWORD_PLACEHOLDER' },
    @{ Input='not a connection string'; Expected='INVALID_FORMAT' }
)
$count = 0
foreach ($case in $cases) {
    $actual = & $validate -ConnectionString $case.Input
    if ($actual -ne $case.Expected) { throw "Validation case $count failed. No input values logged." }
    $count++
}
Write-Host "$count/$count validation tests passed. No credential saved; no remote call."
