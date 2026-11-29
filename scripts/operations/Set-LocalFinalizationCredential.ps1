[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('PlatformAdministration', 'NeonManagement')]
    [string]$Credential
)

function Get-PlatformCredentialValidationFailure {
    param([string]$ConnectionString)
    $builder = [System.Data.Common.DbConnectionStringBuilder]::new()
    # PowerShell adapts this IDictionary: assigning .ConnectionString creates a
    # dictionary key instead of invoking the property setter. Call it explicitly.
    try { $builder.set_ConnectionString($ConnectionString) } catch { return 'INVALID_FORMAT' }
    if (-not $builder.ContainsKey('Username') -or $builder['Username'] -ne 'rass_platform_admin_v1') { return 'INVALID_ROLE' }
    if (-not $builder.ContainsKey('Database') -or $builder['Database'] -ne 'neondb') { return 'INVALID_DATABASE' }
    if (-not $builder.ContainsKey('Host') -or $builder['Host'] -ne 'ep-square-rain-b6i4dhum.c-2.sa-east-1.aws.neon.tech') { return 'INVALID_HOST' }
    if (-not $builder.ContainsKey('Password') -or [string]::IsNullOrWhiteSpace([string]$builder['Password'])) { return 'PASSWORD_REQUIRED' }
    $normalized = ([string]$builder['Password']).Normalize([Text.NormalizationForm]::FormD) -replace '\p{Mn}', ''
    if ($normalized.Trim() -in @('NAO TEM SENHA', 'SEM SENHA', 'PASSWORD', 'CHANGEME')) { return 'PASSWORD_PLACEHOLDER' }
    return $null
}
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Este comando requer Windows/DPAPI.' }
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($repositoryRoot.TrimEnd('\') -ne 'D:\Curso\APP\RassAppControleFin') {
    throw 'Execute somente no repositorio oficial D:\Curso\APP\RassAppControleFin.'
}
$destination = Join-Path $repositoryRoot 'artifacts/private/finalization-credentials'
$filename = Join-Path $destination ($Credential + '.clixml')
if (Test-Path -LiteralPath $filename) {
    throw 'A credencial ja existe. Nenhuma substituicao automatica foi realizada.'
}
& git -C $repositoryRoot check-ignore --quiet -- $filename
if ($LASTEXITCODE -ne 0) { throw 'O destino deve estar ignorado pelo Git.' }

$prompt = if ($Credential -eq 'PlatformAdministration') {
    'Cole a connection string EXISTENTE de rass_platform_admin_v1 (entrada oculta)'
} else {
    'Cole a chave de gerenciamento Neon (entrada oculta)'
}
$secret = Read-Host $prompt -AsSecureString
if ($secret.Length -eq 0) { throw 'Entrada vazia; nada foi salvo.' }
$pointer = [IntPtr]::Zero
try {
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
    $clear = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    if ($Credential -eq 'PlatformAdministration') {
        $failure = Get-PlatformCredentialValidationFailure -ConnectionString $clear
        if ($failure -in @('PASSWORD_REQUIRED', 'PASSWORD_PLACEHOLDER')) {
            throw 'Senha real da role administrativa ausente. Nada foi salvo; nao use texto substituto.'
        }
        if ($failure) {
            throw "Conexao administrativa recusada ($failure). Nada foi salvo; nao use runtime/owner/pooler."
        }
    } elseif (-not $clear.StartsWith('napi_', [StringComparison]::Ordinal) -or $clear -match '\s') {
        throw 'Formato inesperado de chave Neon; nada foi salvo.'
    }
    if (-not (Test-Path -LiteralPath $destination)) {
        New-Item -ItemType Directory -Path $destination | Out-Null
    }
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    $acl.SetOwner($sid)
    $acl.SetAccessRuleProtection($true, $false)
    $inheritance = [Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
    $rule = [Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', $inheritance, 'None', 'Allow')
    $acl.AddAccessRule($rule)
    Set-Acl -LiteralPath $destination -AclObject $acl
    $record = [PSCredential]::new($Credential, $secret)
    $record | Export-Clixml -LiteralPath $filename -NoClobber
    Write-Host 'Credencial salva com DPAPI e acesso restrito ao usuario Windows atual.'
    Write-Host 'Nenhuma conexao, validacao remota ou alteracao de servico foi executada.'
} finally {
    if ($pointer -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
    Remove-Variable clear, builder, secret, record -ErrorAction SilentlyContinue
}
