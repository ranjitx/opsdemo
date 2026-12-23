# Creates ~/opsdemo-v3.env once, then the resource group.
if [ ! -f ~/opsdemo-v3.env ]; then
  S=$(openssl rand -hex 3)
  cat > ~/opsdemo-v3.env <<EOT
export RG=rg-opsdemo-v3
export LOCATION=eastus
export ACR=acropsdemo$S
export ACA_ENV=cae-opsdemo-v3
export PG_SERVER=pg-opsdemo-$S
export SQL_SERVER=sql-opsdemo-$S
export SWA=swa-opsdemo-$S
export DB_USER=opsadmin
export DB_PASSWORD=Aa1_$(openssl rand -hex 12)
export JWT_KEY=$(openssl rand -hex 32)
export LAB_KEY=$(openssl rand -hex 8)
export CLIENT_SECRET=$(openssl rand -hex 32)
EOT
  chmod 600 ~/opsdemo-v3.env
fi
source ~/opsdemo-v3.env
for p in Microsoft.App Microsoft.OperationalInsights Microsoft.ContainerRegistry Microsoft.Web Microsoft.DBforPostgreSQL Microsoft.Sql; do
  az provider register --namespace $p --wait
done
az extension add --name containerapp --upgrade --yes
az group create -n $RG -l $LOCATION -o table
