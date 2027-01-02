$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
$tmp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $tmp | Out-Null
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $ref = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
    [xml]$project = Get-Content -Raw 'Smart-Zapret-Host.csproj'
    $refs = @('/reference:'+(Join-Path $ref 'mscorlib.dll'))
    foreach($r in $project.SelectNodes("//*[local-name()='Reference']")){
        $refs += '/reference:'+(Join-Path $ref ($r.Include+'.dll'))
    }
    $sources = @($project.SelectNodes("//*[local-name()='Compile']")|ForEach-Object {$_.Include})
    $smoke = Join-Path $tmp 'ManagedSmoke.cs'
    Copy-Item 'tests\ManagedSmoke.cs.txt' $smoke
    $exe = Join-Path $tmp 'Check.exe'
    $resources = @()
    foreach($res in $project.SelectNodes("//*[local-name()='EmbeddedResource']")){
        $logical = $res.LogicalName
        if($logical){ $resources += '/resource:'+$res.Include+','+$logical }
    }
    & $csc /noconfig /nostdlib+ /langversion:5 /codepage:65001 /target:exe /platform:x64 /main:Mock "/out:$exe" @resources @refs @sources $smoke
    if($LASTEXITCODE -ne 0){throw 'csc failed'}
    & $exe
    if($LASTEXITCODE -ne 0){throw 'mock checks failed'}
} finally {
    Pop-Location
    if(Test-Path $tmp){Remove-Item -LiteralPath $tmp -Recurse -Force}
}
