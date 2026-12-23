source ~/opsdemo-v3.env
az acr create -g $RG -n $ACR -l $LOCATION --sku Basic --admin-enabled true -o table
az containerapp env create -g $RG -n $ACA_ENV -l $LOCATION --logs-destination none -o table
