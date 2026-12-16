output "key_vault_name" {
  value = azurerm_key_vault.staging.name
}

output "api_urls" {
  value = {
    for name, app in azurerm_container_app.api : name => "https://${app.ingress[0].fqdn}"
  }
}

output "frontend_url" {
  value = local.frontend_url
}

output "postgresql_fqdn" {
  value = azurerm_postgresql_flexible_server.staging.fqdn
}

output "resource_group_name" {
  value = azurerm_resource_group.staging.name
}

output "registry_login_server" {
  value = azurerm_container_registry.staging.login_server
}

output "container_app_environment_id" {
  value = azurerm_container_app_environment.staging.id
}
