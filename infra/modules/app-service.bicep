targetScope = 'resourceGroup'

@secure()
param applicationInsightsConnectionString string
param environmentName string
param linuxFxVersion string
param location string
param resourceNamePrefix string
param skuName string
param tags object
param webAppName string

// One worker is required by the educational in-memory order store and registry.
resource appServicePlan 'Microsoft.Web/serverfarms@2025-03-01' = {
  name: 'plan-${resourceNamePrefix}'
  location: location
  kind: 'linux'
  tags: tags
  sku: {
    name: skuName
    capacity: 1
  }
  properties: {
    reserved: true
  }
}

// Azure's default hostname supplies the public TLS certificate. The frontend
// forwards REST and WebSocket upgrades to the HTTP/1.1 worker listener.
resource appService 'Microsoft.Web/sites@2025-03-01' = {
  name: webAppName
  location: location
  kind: 'app,linux'
  tags: tags
  properties: {
    clientAffinityEnabled: false
    httpsOnly: true
    serverFarmId: appServicePlan.id
    siteConfig: {
      alwaysOn: true
      healthCheckPath: '/health'
      appSettings: [
        {
          name: 'Kestrel__Endpoints__Http__Url'
          value: 'http://0.0.0.0:8080'
        }
        {
          name: 'Kestrel__Endpoints__Http__Protocols'
          value: 'Http1'
        }
        {
          name: 'Transport__EnableExperimentalWebTransport'
          value: 'false'
        }
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: applicationInsightsConnectionString
        }
        {
          name: 'ASPNETCORE_ENVIRONMENT'
          value: environmentName == 'prod' ? 'Production' : 'Staging'
        }
        {
          name: 'OTEL_RESOURCE_ATTRIBUTES'
          value: 'service.name=realtime-webtransport,deployment.environment.name=${environmentName}'
        }
      ]
      ftpsState: 'Disabled'
      http20Enabled: true
      webSocketsEnabled: true
      linuxFxVersion: linuxFxVersion
      minTlsVersion: '1.2'
      scmMinTlsVersion: '1.2'
    }
  }
}

output appServiceName string = appService.name
output appServiceUrl string = 'https://${appService.properties.defaultHostName}'
output webSocketFallbackUrl string = 'wss://${appService.properties.defaultHostName}/ws-fallback'
