variable "superadmin_bootstrap_image_tag" {
  description = "ProfileApi image tag containing the bootstrap command. Leave empty to omit the job."
  type        = string
  default     = ""
}

variable "superadmin_clerk_user_id" {
  description = "Legacy Clerk user ID included alongside superadmin_clerk_user_ids when set."
  type        = string
  default     = ""
}

variable "superadmin_clerk_user_ids" {
  description = "Clerk user IDs to grant SuperAdmin access when the bootstrap job runs."
  type        = list(string)
  default     = []
  nullable    = false

  validation {
    condition     = alltrue([for id in var.superadmin_clerk_user_ids : can(regex("^user_[A-Za-z0-9]+$", id))])
    error_message = "Provide exact Clerk user IDs starting with user_."
  }
}

variable "superadmin_clerk_emails" {
  description = "Verified primary Clerk emails to grant SuperAdmin access when the bootstrap job runs."
  type        = list(string)
  default     = []
  nullable    = false

  validation {
    condition     = alltrue([for email in var.superadmin_clerk_emails : can(regex("^[^@\\s]+@[^@\\s]+$", email))])
    error_message = "Provide email addresses without display names or surrounding whitespace."
  }
}

resource "azurerm_container_app_job" "superadmin_bootstrap" {
  count = var.superadmin_bootstrap_image_tag != "" ? 1 : 0

  name                         = "profile-api-bootstrap-superadmin"
  resource_group_name          = azurerm_resource_group.staging.name
  location                     = azurerm_resource_group.staging.location
  container_app_environment_id = azurerm_container_app_environment.staging.id
  workload_profile_name        = "Consumption"
  replica_timeout_in_seconds   = 120
  replica_retry_limit          = 0
  tags                         = local.tags

  manual_trigger_config {
    parallelism              = 1
    replica_completion_count = 1
  }

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.apis.id]
  }

  registry {
    server   = azurerm_container_registry.staging.login_server
    identity = azurerm_user_assigned_identity.apis.id
  }

  secret {
    name                = "database-connection"
    identity            = azurerm_user_assigned_identity.apis.id
    key_vault_secret_id = "${azurerm_key_vault.staging.vault_uri}secrets/profile-api-database"
  }

  secret {
    name                = "clerk-bootstrap-key"
    identity            = azurerm_user_assigned_identity.apis.id
    key_vault_secret_id = "${azurerm_key_vault.staging.vault_uri}secrets/clerk-bootstrap-secret-key"
  }

  template {
    container {
      name   = "profile-api"
      image  = "${azurerm_container_registry.staging.login_server}/profile-api:${var.superadmin_bootstrap_image_tag}"
      args   = ["--bootstrap-superadmin"]
      cpu    = 0.25
      memory = "0.5Gi"

      env {
        name        = "ConnectionStrings__ProfileDb"
        secret_name = "database-connection"
      }

      env {
        name  = "Clerk__Authority"
        value = var.clerk_authority
      }

      env {
        name  = "Bootstrap__SuperAdminClerkUserId"
        value = var.superadmin_clerk_user_id
      }

      dynamic "env" {
        for_each = var.superadmin_clerk_user_ids
        content {
          name  = "Bootstrap__SuperAdminClerkUserIds__${env.key}"
          value = env.value
        }
      }

      dynamic "env" {
        for_each = var.superadmin_clerk_emails
        content {
          name  = "Bootstrap__SuperAdminClerkEmails__${env.key}"
          value = env.value
        }
      }

      env {
        name        = "Bootstrap__ClerkSecretKey"
        secret_name = "clerk-bootstrap-key"
      }
    }
  }

  lifecycle {
    precondition {
      condition = var.deploy_apis && (
        var.superadmin_clerk_user_id == ""
        ? length(var.superadmin_clerk_user_ids) + length(var.superadmin_clerk_emails) > 0
        : can(regex("^user_[A-Za-z0-9]+$", var.superadmin_clerk_user_id))
      )
      error_message = "The bootstrap job requires the API deployment settings and at least one Clerk user ID or email address."
    }
  }

  depends_on = [azurerm_role_assignment.registry_pull, azurerm_role_assignment.database_secrets]
}
