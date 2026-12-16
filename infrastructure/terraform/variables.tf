variable "deploy_apis" {
  description = "Deploy the API containers once their images and database secrets exist."
  type        = bool
  default     = false
}

variable "api_image_tag" {
  description = "Registry tag shared by the ProfileApi and QueueApi images for this deployment."
  type        = string
  default     = ""
}

variable "frontend_image_tag" {
  description = "Registry tag for the frontend image. Leave empty to omit the frontend from the deployment."
  type        = string
  default     = ""
  nullable    = false

  validation {
    condition     = var.frontend_image_tag == "" || can(regex("^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$", var.frontend_image_tag))
    error_message = "Provide a valid Docker image tag or leave it empty."
  }
}

variable "clerk_authority" {
  description = "HTTPS issuer URL for the staging Clerk instance."
  type        = string
  default     = ""
}

variable "postgresql_admin_password" {
  description = "Administrator password supplied when creating or rotating staging PostgreSQL."
  type        = string
  sensitive   = true
  ephemeral   = true
}

variable "subscription_id" {
  description = "Azure subscription ID for SmartQueue staging."
  type        = string
}

variable "location" {
  description = "Azure region for the staging resources."
  type        = string
  default     = "westeurope"
}

variable "name_suffix" {
  description = "Unique lowercase suffix for the registry and staging resources."
  type        = string

  validation {
    condition     = can(regex("^[a-z0-9]{4,10}$", var.name_suffix))
    error_message = "Use 4 to 10 lowercase letters or digits."
  }
}
