# SmartQueue Azure MVP

Terraform creates a resource group, Basic Azure Container Registry, Log
Analytics workspace, Container Apps environment, and private PostgreSQL 17
server with one `smartqueue` database. The default region is
West Europe. Choose a different region if your subscription requires it.

## Preview the changes

With the Azure CLI and Terraform 1.11 or later installed, run from the repository root.

```bash
az login
az account set --subscription '<subscription-id>'
az provider register --namespace Microsoft.App --wait
export TF_VAR_subscription_id='<subscription-id>'
export TF_VAR_location='<allowed-region-code>'
export TF_VAR_name_suffix='<unique-suffix>'
read -rs -p 'Staging PostgreSQL admin password: ' TF_VAR_postgresql_admin_password
export TF_VAR_postgresql_admin_password
terraform -chdir=infrastructure/terraform init
terraform -chdir=infrastructure/terraform validate
terraform -chdir=infrastructure/terraform plan
```

Replace the placeholders before running the commands. For Azure for Students,
choose a region allowed by your subscription that offers Container Apps
Consumption and PostgreSQL Flexible Server B1ms. Poland Central
(`polandcentral`) worked for SmartQueue's PostgreSQL B1ms deployment. Choose 4 to 10
lowercase letters or digits for the suffix so the registry name is globally unique.
Review the subscription, region, planned resources, and Azure charges before
applying the plan. Keep local state out of Git and configure shared state before
multiple people or CI manage this deployment.

After a failed apply, wait for Azure operations to finish before generating a
fresh plan. If Key Vault creation failed during polling, check whether Azure
created the vault and import it if it exists outside Terraform state. If
PostgreSQL reports a missing delegated subnet, confirm the subnet has reached
`Succeeded` before retrying. When starting over after deleting the resource
group, use a fresh suffix to avoid reusing a soft-deleted vault name.

Terraform passes the PostgreSQL admin password through a write-only field.
Use a unique password from your password manager and keep it available for
apply. Increment the write-only password version when rotating it.

The database uses a Burstable B1ms instance with 32 GiB of storage and has public
network access disabled. The Container Apps environment and database use separate
subnets in the same virtual network. If you already applied the earlier
foundation, review the plan carefully because adding a subnet replaces the
Container Apps environment.

## Deploy the APIs

Apply the foundation with `deploy_apis = false` first. It also creates Key
Vault and a managed identity that can pull registry images and read vault secrets.

1. Build the two API images using the `backend` directory as the Docker build
   context. Push them to the registry as `profile-api` and `queue-api` with
   the same release tag.
2. In Key Vault, add `profile-api-database` and `queue-api-database` as
   PostgreSQL connection strings. Use the private PostgreSQL hostname, database
   `smartqueue`, and `SSL Mode=VerifyFull`. The API logins need permission to
   run their startup migrations. QueueApi also needs read access to the profile
   schema. ProfileApi needs read access to `queue.queues`, `queue.counters`, and
   `queue.counter_assignments`, plus permission to update `"EndedAt"` on
   `queue.counter_assignments` when it revokes an organization's staff access.
   The account adding secrets needs the Key Vault Secrets Officer role on the
   staging vault. ProfileApi verifies new profiles through Clerk using
   the existing `clerk-bootstrap-secret-key` vault secret. Set it to the secret
   key for the same instance as `TF_VAR_clerk_authority`. For an existing
   deployment, apply the Terraform configuration before releasing the updated
   ProfileApi image.
3. Set `TF_VAR_deploy_apis=true`, `TF_VAR_api_image_tag` to the pushed tag, and
   `TF_VAR_clerk_authority` to the staging Clerk issuer. Review the plan before
   applying. The apps expose HTTPS endpoints publicly, so use synthetic data.
4. Read the API URLs with `terraform -chdir=infrastructure/terraform output
   api_urls` and check `/health` and `/api/queues` on QueueApi. Check
   `/health` on ProfileApi.

Before messaging is enabled, each API scales between zero and one replica
with 0.5 vCPU and 1 GiB RAM per replica. The first request after inactivity
may take longer while the app starts.
Keep the replica limit at one while each API applies migrations on startup.
ProfileApi must finish migrating before QueueApi can serve requests that read
profile data.

## Provision messaging

Set `deploy_service_bus = true` to add the Standard Service Bus namespace,
the `ticket-events` topic, and the `notification-worker` subscription.
Keep the existing API inputs enabled and use the same Terraform state so the
next plan retains the deployed APIs. Standard has an hourly base charge, so
review the plan and pricing before applying.

Push updated `queue-api` and `notification-worker` images under the same new
tag, then set `deploy_messaging_apps = true` and `messaging_image_tag` to that
tag. Keep `api_image_tag` at the deployed ProfileApi tag. Review a fresh plan
before applying.

Terraform grants QueueApi send access to the topic and NotificationWorker
receive access to its subscription through separate managed identities.
NotificationWorker runs without ingress and uses the existing
`queue-api-database` Key Vault secret. Both messaging services keep one
replica running so the outbox and subscription can drain without HTTP traffic.

## Seed the demo environment

Use the demo jobs only for environments intended for synthetic data. The jobs
are optional and run manually inside the same private network as the APIs.
They add a demo organization with staffed, unstaffed, and paused queue
scenarios. Re-running them keeps existing records and tickets. The QueueApi job
fails if the demo assignment conflicts with an existing active assignment.

1. Make sure both APIs have started and applied their database migrations.
   Have the designated Clerk test account create a SmartQueue profile first.
2. Push both API images with the new seed command under a dedicated tag.
   Set `demo_seed_image_tag` to that tag and `demo_staff_clerk_user_id` to
   the test account's Clerk user ID. Keep the existing API and messaging
   settings when planning so the deployed apps remain in the configuration.
3. After applying the plan, start `profile-api-demo-seed` from **Container Apps
   Jobs** in Azure Portal and wait for its execution to succeed. Then start
   `queue-api-demo-seed` and wait for it to succeed.
4. Call QueueApi's `GET /api/queues` and look for **Demo Queue** and
   **Paused Demo Queue**. Use a Clerk visitor test account to join the open
   queue when checking notification delivery.

## Bootstrap SuperAdmins

Choose Clerk accounts with verified primary emails. Keep the secret key for that
Clerk instance in Key Vault as `clerk-bootstrap-secret-key`. Push a ProfileApi
image that supports granting SuperAdmin access on existing databases and set its
tag and the Clerk emails in your local Terraform inputs.

```hcl
superadmin_bootstrap_image_tag = "superadmin-bootstrap-3"
superadmin_clerk_emails        = ["first@example.com", "second@example.com"]
```

The job resolves each address to exactly one Clerk account with that verified
primary email. You can also designate accounts by `superadmin_clerk_user_ids`
or the legacy `superadmin_clerk_user_id`. Keep the other existing deployment
inputs when planning.

After applying the plan and letting ProfileApi finish its migrations, run
`bootstrap-superadmin` in **Configure Azure deployment**. The job creates missing
profiles from Clerk and grants all configured accounts the SuperAdmin role in one
transaction on either an existing or a fresh database. Accounts must already exist
in Clerk and can receive access before their first SmartQueue sign-in. Each run
restores the role for configured accounts and leaves other users' roles intact.
To remove permanent access for an account, remove it from the deployment inputs,
apply the updated job configuration, and change its role in the dashboard.

## Deploy backend images from GitHub Actions

Pull requests run the existing CI build. When a change under `backend/`
lands on `main`, the deployment workflow compares the code with each app's
currently deployed commit. It builds the affected Docker images, tags them
with the Git commit and workflow run, and pushes them to Azure Container
Registry. It then updates the existing Azure Container Apps and waits for
each new revision to become ready. App URLs stay stable.
Use branch protection on `main` to require the PR build before merging.

Terraform provisions the infrastructure and sets each app's initial image.
GitHub Actions owns subsequent app image updates. Terraform preserves those
image choices during later infrastructure changes. The seed and bootstrap
jobs keep their own Terraform-managed tags.

Before enabling the workflow, create the `azure-deploy` GitHub environment
and restrict it to `main`. Set `ACR_NAME`, `AZURE_RESOURCE_GROUP`,
`AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID` as
environment variables. Configure a dedicated Azure identity with a GitHub OIDC
federated credential for that environment. Grant it registry-scoped `Reader`
and `AcrPush` permissions for the current RBAC registry, and `Container Apps
Contributor` on each of the three existing backend apps.

On the first automatic run, apps using older tags such as `mvp-2` get one
baseline deployment. A manual run on `main` can deploy a single backend
service, the messaging pair, or all three. The run summary records image
tags and Azure revision names.

## Configure a deployment from GitHub Actions

CI checks Terraform formatting and validates the configuration on pull requests
and pushes to `main` or `develop`. The validation job runs without Azure credentials.

The **Configure Azure deployment** workflow runs manually from `main`. Create
an `azure-setup` GitHub environment restricted to `main` and federate its Azure
identity with GitHub OIDC. Set `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`,
`AZURE_SUBSCRIPTION_ID`, `AZURE_RESOURCE_GROUP`, and `AZURE_KEY_VAULT_NAME` as
environment variables. The resource group and vault names come from Terraform's
`resource_group_name` and `key_vault_name` outputs.

Grant the setup identity **Key Vault Secrets Officer** on the project vault if
it will sync secrets. Grant it **Reader** on the existing API apps and
**Container Apps Jobs Operator** on the jobs it will run.

1. Apply the Terraform foundation to create the vault. When running secret
   setup, store `PROFILE_API_DATABASE`, `QUEUE_API_DATABASE`, and
   `CLERK_SECRET_KEY` as GitHub environment secrets. Use the complete
   PostgreSQL connection strings and the Clerk key for this environment.
   Run `sync-secrets` to write the three values to Key Vault. Run it again
   when those values change.
2. Deploy the apps and enable the desired jobs in Terraform. Run
   `bootstrap-superadmin` after provisioning a fresh database or updating the
   configured accounts. The workflow waits for ProfileApi health and for the
   bootstrap job to succeed.
3. For synthetic data, run `seed-demo` or `bootstrap-and-seed`. The configured
   demo staff user must already have a SmartQueue profile. The workflow checks
   both APIs and runs the ProfileApi seed before the QueueApi seed.

Terraform applies still use the existing state. Migrate that state to a shared
backend before adding Terraform apply to GitHub Actions.
