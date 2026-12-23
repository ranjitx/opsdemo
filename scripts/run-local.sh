# Starts OPA and all four .NET apps. Press Ctrl+C to stop them.
set -e
source .env
export Jwt__Key=$JWT_KEY Auth__LabKey=$LAB_KEY Auth__ClientSecret=$CLIENT_SECRET
export ServiceAuth__ClientId=microservice-a-client ServiceAuth__ClientSecret=$CLIENT_SECRET
export ServiceAuth__TokenUrl=http://localhost:8081/connect/token
export Opa__Url=http://localhost:8181 Inventory__Url=http://localhost:8083
export ReverseProxy__Clusters__identity__Destinations__d1__Address=http://localhost:8081/
export ReverseProxy__Clusters__orders__Destinations__d1__Address=http://localhost:8082/
export ReverseProxy__Clusters__inventory__Destinations__d1__Address=http://localhost:8083/

docker rm -f opa-local >/dev/null 2>&1 || true
docker build -q -t opa-service:local opa
docker run -d --rm --name opa-local -p 8181:8181 opa-service:local >/dev/null
dotnet build OpsDemo.sln
trap 'docker stop opa-local >/dev/null 2>&1; kill 0' EXIT
run() { dotnet run --no-build --no-launch-profile --project src/$1 -- --urls http://localhost:$2 & }
run ApiGateway 8080
run IdentityService 8081
run OrdersApi 8082
run InventoryApi 8083
wait
