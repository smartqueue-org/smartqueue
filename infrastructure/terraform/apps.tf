data "azurerm_client_config" "current" {}

locals {
  api_connection_keys = {
    profile-api = "ConnectionStrings__ProfileDb"
    queue-api   = "ConnectionStrings__QueueDb"
  }
  messaging_api_settings = var.deploy_messaging_apps ? {
    ServiceBus__FullyQualifiedNamespace = local.service_bus_hostname
    ServiceBus__ManagedIdentityClientId = azurerm_user_assigned_identity.messaging["queue-publisher"].client_id
    ServiceBus__TopicName               = azurerm_servicebus_topic.ticket_events[0].name
  } : {}
}

resource "azurerm_key_vault" "staging" {
  name                       = "kv-sq-mvp-${var.name_suffix}"
  location                   = azurerm_resource_group.staging.location
  resource_group_name        = azurerm_resource_group.staging.name
  tenant_id                  = data.azurerm_client_config.current.tenant_id
  sku_name                   = "standard"
  rbac_authorization_enabled = true
  tags                       = local.tags
}

resource "azurerm_user_assigned_identity" "apis" {
  name                = "id-api-${local.name}"
  location            = azurerm_resource_group.staging.location
  resource_group_name = azurerm_resource_group.staging.name
  tags                = local.tags
}

resource "azurerm_role_assignment" "registry_pull" {
  scope                = azurerm_container_registry.staging.id
  role_definition_name = "AcrPull"
  principal_id         = azurerm_user_assigned_identity.apis.principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "database_secrets" {
  scope                = azurerm_key_vault.staging.id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.apis.principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_container_app" "api" {
  for_each = var.deploy_apis ? local.api_connection_keys : {}

  name                         = each.key
  resource_group_name          = azurerm_resource_group.staging.name
  container_app_environment_id = azurerm_container_app_environment.staging.id
  revision_mode                = "Single"
  workload_profile_name        = "Consumption"
  tags                         = local.tags

  identity {
    type = "UserAssigned"
    identity_ids = concat(
      [azurerm_user_assigned_identity.apis.id],
      each.key == "queue-api" && var.deploy_messaging_apps ? [azurerm_user_assigned_identity.messaging["queue-publisher"].id] : []
    )
  }

  registry {
    server   = azurerm_container_registry.staging.login_server
    identity = azurerm_user_assigned_identity.apis.id
  }

  secret {
    name                = "database-connection"
    identity            = azurerm_user_assigned_identity.apis.id
    key_vault_secret_id = "${azurerm_key_vault.staging.vault_uri}secrets/${each.key}-database"
  }

  dynamic "secret" {
    for_each = each.key == "profile-api" ? [1] : []
    content {
      name                = "clerk-secret-key"
      identity            = azurerm_user_assigned_identity.apis.id
      key_vault_secret_id = "${azurerm_key_vault.staging.vault_uri}secrets/clerk-bootstrap-secret-key"
    }
  }

  ingress {
    external_enabled = true
    target_port      = 8080

    traffic_weight {
      latest_revision = true
      percentage      = 100
    }
  }

  template {
    min_replicas = each.key == "queue-api" && var.deploy_messaging_apps ? 1 : 0
    max_replicas = 1

    container {
      name   = each.key
      image  = "${azurerm_container_registry.staging.login_server}/${each.key}:${each.key == "queue-api" && var.deploy_messaging_apps ? var.messaging_image_tag : var.api_image_tag}"
      cpu    = 0.5
      memory = "1Gi"

      env {
        name        = each.value
        secret_name = "database-connection"
      }

      env {
        name  = "Clerk__Authority"
        value = var.clerk_authority
      }

      dynamic "env" {
        for_each = local.deploy_frontend ? [local.frontend_url] : []
        content {
          name  = "Cors__AllowedOrigins__0"
          value = env.value
        }
      }

      dynamic "env" {
        for_each = each.key == "profile-api" ? [1] : []
        content {
          name        = "Clerk__SecretKey"
          secret_name = "clerk-secret-key"
        }
      }

      dynamic "env" {
        for_each = each.key == "queue-api" ? local.messaging_api_settings : {}
        content {
          name  = env.key
          value = env.value
        }
      }

      readiness_probe {
        transport = "HTTP"
        port      = 8080
        path      = "/health"
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].container[0].image]
    precondition {
      condition     = var.api_image_tag != "" && startswith(var.clerk_authority, "https://")
      error_message = "Set an API image tag and an HTTPS Clerk authority before deploying the APIs."
    }
  }

  depends_on = [azurerm_role_assignment.registry_pull, azurerm_role_assignment.database_secrets, azurerm_role_assignment.service_bus_sender]
}
