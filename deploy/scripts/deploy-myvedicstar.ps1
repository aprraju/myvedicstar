[CmdletBinding()]
param(
    [string] $ImageTag = $env:IMAGE_TAG,
    [string] $RegistryName = $env:REGISTRY_NAME,
    [string] $ResourceGroup = $env:RESOURCE_GROUP_NAME,
    [string] $ContainerAppName = 'ca-myvedicstar-api-prod'
)

$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/deploy-app.ps1" -Api Star -Environment prod -ImageTag $ImageTag `
    -ContainerAppName $ContainerAppName -RegistryName $RegistryName -ResourceGroup $ResourceGroup
