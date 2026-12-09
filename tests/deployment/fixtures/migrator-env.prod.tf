# Fixture mirroring terraform/environments/prod/main.tf migrator_env (myvedicstar-infra).
# Kept in step with the Terraform by hand; the test only compares this map against migrate.sh.

migrator_env = {
  AZURE_CLIENT_ID           = azurerm_user_assigned_identity.migrator.client_id
  IDENTITY_ENDPOINT         = "http://localhost:42356/msi/token"
  IDENTITY_HEADER           = var.migrator_identity_header
  Database__Host            = module.postgresql.fqdn
  Database__Name            = module.postgresql.database_name
  Database__Username        = azurerm_user_assigned_identity.migrator.name
  Database__AppRoleName     = azurerm_user_assigned_identity.api.name
  Database__AppRoleObjectId = azurerm_user_assigned_identity.api.principal_id
}
