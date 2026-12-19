# Offline AST checks only. Never invoke or dot-source an operational script.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$checks = 0

function Assert-Safety([bool]$Condition, [string]$Reason) {
    if (-not $Condition) { throw "FAIL: $Reason" }
    $script:checks++
}

function Parse-Source([string]$Source) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseInput($Source, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw 'PowerShell syntax invalid; details suppressed to protect literals.' }
    return $ast
}

function Get-Literal($Node) {
    if ($Node -is [Management.Automation.Language.StatementBlockAst]) {
        if ($Node.Statements.Count -ne 1) { return $null }
        return Get-Literal $Node.Statements[0]
    }
    if ($Node -is [Management.Automation.Language.PipelineAst]) {
        if ($Node.PipelineElements.Count -ne 1) { return $null }
        return Get-Literal $Node.PipelineElements[0]
    }
    if ($Node -is [Management.Automation.Language.CommandExpressionAst]) {
        return Get-Literal $Node.Expression
    }
    if ($Node -is [Management.Automation.Language.StringConstantExpressionAst]) { return $Node.Value }
    if ($Node -is [Management.Automation.Language.ExpandableStringExpressionAst] -and $Node.NestedExpressions.Count -eq 0) {
        return $Node.Value
    }
    return $null
}

function Find-CredentialIssues($Ast, [string]$File) {
    $Ast.FindAll({ param($a) $a -is [Management.Automation.Language.AssignmentStatementAst] }, $true) | ForEach-Object {
        $assignment = $_
        $name = if ($assignment.Left -is [Management.Automation.Language.VariableExpressionAst]) { $assignment.Left.VariablePath.UserPath } else { '' }
        if ($name -match '(?i)(admin|owner|staff|manager|privileg|credential).*(password|secret|token|username)|(?:password|secret|token).*(admin|owner|staff|manager|privileg)') {
            $literal = Get-Literal $assignment.Right
            if (-not [string]::IsNullOrWhiteSpace($literal)) {
                [pscustomobject]@{ File=$File; Line=$assignment.Extent.StartLineNumber; Type='PRIVILEGED_LITERAL_ASSIGNMENT' }
            }
        }
    }
    $Ast.FindAll({ param($a) $a -is [Management.Automation.Language.HashtableAst] }, $true) | ForEach-Object {
        $table = $_
        $values = @{}
        foreach ($entry in $table.KeyValuePairs) {
            $key = Get-Literal $entry.Item1
            if ($null -ne $key) { $values[$key] = Get-Literal $entry.Item2 }
        }
        $parent = $table.Parent
        while ($null -ne $parent -and $parent -isnot [Management.Automation.Language.AssignmentStatementAst]) { $parent=$parent.Parent }
        $name = if ($null -ne $parent -and $parent.Left -is [Management.Automation.Language.VariableExpressionAst]) { $parent.Left.VariablePath.UserPath } else { '' }
        $identityLiteral = @('usernameOrEmail','username','user','userId') | Where-Object { -not [string]::IsNullOrWhiteSpace($values[$_]) }
        $secretLiteral = @('password','secret','token','accessToken','clientSecret') | Where-Object { -not [string]::IsNullOrWhiteSpace($values[$_]) }
        if ($secretLiteral.Count -and ($identityLiteral.Count -or $name -match '(?i)admin|owner|staff|manager|privileg|credential')) {
            [pscustomobject]@{ File=$File; Line=$table.Extent.StartLineNumber; Type='HARDCODED_CREDENTIAL_OBJECT' }
        }
    }
}

function Find-FixedPasswordFields($Ast, [string]$File) {
    $Ast.FindAll({ param($a) $a -is [Management.Automation.Language.HashtableAst] }, $true) | ForEach-Object {
        foreach ($entry in $_.KeyValuePairs) {
            $key = Get-Literal $entry.Item1
            if ($key -match '^(?i:password|oldPassword|newPassword|confirmNewPassword)$') {
                $literal = Get-Literal $entry.Item2
                if (-not [string]::IsNullOrWhiteSpace($literal)) {
                    [pscustomobject]@{ File=$File; Line=$entry.Item1.Extent.StartLineNumber; Type='FIXED_PASSWORD_REQUEST_FIELD' }
                }
            }
        }
    }
}

# Synthetic inputs below are parsed only, not run; output never contains their values.
foreach ($example in @('$body = @{ password = ''fixture-only'' }', '$body = @{ newPassword = ''fixture-only'' }')) {
    Assert-Safety (@(Find-FixedPasswordFields (Parse-Source $example) 'synthetic-input').Count -gt 0) 'Fixed password-field regression was not detected.'
}
Assert-Safety (@(Find-FixedPasswordFields (Parse-Source '$body = @{ password = $fixturePassword }') 'synthetic-input').Count -eq 0) 'Generated fixture reference must not count as a fixed password.'
foreach ($example in @(
    '$adminLoginBody = @{ usernameOrEmail = ''synthetic-only''; password = ''fixture-only'' }',
    '$adminPassword = ''fixture-only''',
    '$adminToken = ''fixture-only''',
    '$request = @{ usernameOrEmail = ''synthetic-only''; password = ''fixture-only'' }',
    '$adminBody = @{ usernameOrEmail = $env:TEST_ID; password = ''fixture-only'' }'
)) {
    Assert-Safety (@(Find-CredentialIssues (Parse-Source $example) 'synthetic-input').Count -gt 0) 'Scanner failed to reject a synthetic privileged credential.'
}
$runtimeInput = '$adminBody = @{ usernameOrEmail = $env:TEST_ID; password = $env:TEST_PASSWORD }'
Assert-Safety (@(Find-CredentialIssues (Parse-Source $runtimeInput) 'synthetic-input').Count -eq 0) 'Scanner incorrectly rejected nonliteral runtime input.'

$target = Join-Path $repo 'test_api.ps1'
$source = [IO.File]::ReadAllText($target)
$ast = Parse-Source $source
$fixedFields = @(Find-FixedPasswordFields $ast 'test_api.ps1')
foreach ($issue in $fixedFields) { Write-Output ("{0}:{1}: {2}" -f $issue.File,$issue.Line,$issue.Type) }
Assert-Safety ($fixedFields.Count -eq 0) 'Legacy operational runner must not contain fixed password request fields.'
Assert-Safety ($null -eq $ast.ParamBlock -and $null -eq $ast.DynamicParamBlock -and $null -eq $ast.BeginBlock -and $null -eq $ast.ProcessBlock) 'Disabled runner must not have executable preamble blocks or parameter defaults.'
Assert-Safety ($ast.UsingStatements.Count -eq 0 -and $ast.EndBlock.Traps.Count -eq 0) 'Disabled runner must not preload modules or intercept its entry guard.'
Assert-Safety ($ast.EndBlock.Statements[0] -is [Management.Automation.Language.ThrowStatementAst]) 'First executable statement must unconditionally block the legacy runner.'
Assert-Safety ((Get-Literal $ast.EndBlock.Statements[0].Pipeline) -like 'SPORTHUB_LEGACY_API_TEST_DISABLED:*') 'Expected disabled-runner sentinel missing.'
$variables = $ast.FindAll({ param($a) $a -is [Management.Automation.Language.VariableExpressionAst] }, $true)
Assert-Safety (@($variables | Where-Object { $_.VariablePath.UserPath -match '^(?i:adminLoginBody|adminAuth|adminToken|adminHeaders)$' }).Count -eq 0) 'Legacy privileged login/header pipeline must be removed.'
Assert-Safety ($source -notmatch '/api/admin/') 'Legacy ADMIN endpoints must not remain executable in this runner.'
Assert-Safety ($source.Contains('$regBody') -and $source.Contains('$changePassBody') -and $source.Contains('$loginNewPassBody')) 'Quarantined synthetic USER scenarios must be preserved.'

# Git enumerates filenames only. Ignore test fixtures and never open .env/User Secrets.
Push-Location $repo
try {
    $files = @(& git ls-files --cached --others --exclude-standard -- '*.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate operational scripts.' }
    $operational = @($files | Sort-Object -Unique | Where-Object { $_ -notmatch '(^|/)(tests|\.local-database|node_modules|bin|obj)/' })
    $issues = @()
    foreach ($file in $operational) {
        $text = [IO.File]::ReadAllText((Join-Path $repo $file))
        $issues += @(Find-CredentialIssues (Parse-Source $text) $file)
    }
    foreach ($issue in $issues) { Write-Output ("{0}:{1}: {2}" -f $issue.File,$issue.Line,$issue.Type) }
    Assert-Safety ($issues.Count -eq 0) 'Operational credential scan failed; inspect locations without logging values.'
} finally { Pop-Location }

Write-Output ("PASS: {0} offline checks; {1} operational scripts scanned; target runner was NOT executed." -f $checks,$operational.Count)
