targetScope = 'subscription'

@minLength(2)
@maxLength(24)
param applicationName string

@allowed([
  'dev'
  'staging'
  'prod'
])
param environmentName string
param location string

@minLength(2)
@maxLength(6)
param locationCode string

@description('Linux App Service plan supporting Always On.')
param appServicePlanSkuName string = 'B1'

@description('Verify the .NET runtime is available in the target Azure region before deployment.')
param linuxFxVersion string = 'DOTNETCORE|11.0'

param additionalTags object = {}

var resourceNamePrefix = '${applicationName}-${environmentName}-${locationCode}'
var tags = union(additionalTags, {
  application: applicationName
  environment: environmentName
  managedBy: 'Bicep'
  workload: 'realtime-webtransport'
})

resource environmentResourceGroup 'Microsoft.Resources/resourceGroups@2025-04-01' = {
  name: 'rg-${resourceNamePrefix}'
  location: location
  tags: tags
}

module observability 'modules/observability.bicep' = {
  name: 'observability'
  scope: environmentResourceGroup
  params: {
    location: location
    resourceNamePrefix: resourceNamePrefix
    tags: tags
  }
}

module appService 'modules/app-service.bicep' = {
  name: 'app-service'
  scope: environmentResourceGroup
  params: {
    applicationInsightsConnectionString: observability.outputs.applicationInsightsConnectionString
    environmentName: environmentName
    linuxFxVersion: linuxFxVersion
    location: location
    resourceNamePrefix: resourceNamePrefix
    skuName: appServicePlanSkuName
    tags: tags
    webAppName: 'app-${resourceNamePrefix}-${uniqueString(subscription().id, environmentName)}'
  }
}

output resourceGroupName string = environmentResourceGroup.name
output resourceGroupId string = environmentResourceGroup.id
output appServiceName string = appService.outputs.appServiceName
output appServiceUrl string = appService.outputs.appServiceUrl
output webSocketFallbackUrl string = appService.outputs.webSocketFallbackUrl
output webTransportEnabled bool = false
output applicationInsightsName string = observability.outputs.applicationInsightsName
