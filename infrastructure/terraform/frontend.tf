locals {
  deploy_frontend = var.frontend_image_tag != ""
  frontend_url    = local.deploy_frontend ? "https://${azurerm_container_app.frontend[0].ingress[0].fqdn}" : null
}

resource "azurerm_user_assigned_identity" "frontend" {
  count = local.deploy_frontend ? 1 : 0

  name                = "id-frontend-${local.name}"
  location            = azurerm_resource_group.staging.location
  resource_group_name = azurerm_resource_group.staging.name
  tags                = local.tags
}

resource "azurerm_role_assignment" "frontend_registry_pull" {
  count = local.deploy_frontend ? 1 : 0

  scope                = azurerm_container_registry.staging.id
  role_definition_name = "AcrPull"
  principal_id         = azurerm_user_assigned_identity.frontend[0].principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "frontend_clerk_secret" {
  count = local.deploy_frontend ? 1 : 0

  scope                = "${azurerm_key_vault.staging.id}/secrets/clerk-bootstrap-secret-key"
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.frontend[0].principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_container_app" "frontend" {
  count = local.deploy_frontend ? 1 : 0

  name                         = "frontend"
  resource_group_name          = azurerm_resource_group.staging.name
  container_app_environment_id = azurerm_container_app_environment.staging.id
  revision_mode                = "Single"
  workload_profile_name        = "Consumption"
  tags                         = local.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.frontend[0].id]
  }

  registry {
    server   = azurerm_container_registry.staging.login_server
    identity = azurerm_user_assigned_identity.frontend[0].id
  }

  secret {
    name                = "clerk-secret-key"
    identity            = azurerm_user_assigned_identity.frontend[0].id
    key_vault_secret_id = "${azurerm_key_vault.staging.vault_uri}secrets/clerk-bootstrap-secret-key"
  }

  ingress {
    external_enabled = true
    target_port      = 3000

    traffic_weight {
      latest_revision = true
      percentage      = 100
    }
  }

  template {
    min_replicas = 0
    max_replicas = 1

    container {
      name   = "frontend"
      image  = "${azurerm_container_registry.staging.login_server}/frontend:${var.frontend_image_tag}"
      cpu    = 0.5
      memory = "1Gi"

      env {
        name        = "CLERK_SECRET_KEY"
        secret_name = "clerk-secret-key"
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].container[0].image]

    precondition {
      condition     = var.deploy_apis
      error_message = "Set deploy_apis to true when deploying the frontend."
    }
  }

  depends_on = [azurerm_role_assignment.frontend_registry_pull, azurerm_role_assignment.frontend_clerk_secret]
}
