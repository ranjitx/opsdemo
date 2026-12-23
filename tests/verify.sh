# Usage: GATEWAY_URL=https://... LAB_KEY=... bash verify.sh
: "${GATEWAY_URL:?}" "${LAB_KEY:?}"
J='Content-Type: application/json'
token() {
  curl -s --max-time 90 -X POST $GATEWAY_URL/connect/token \
    --data-urlencode grant_type=password --data-urlencode username=$1 \
    --data-urlencode "password=$LAB_KEY" | jq -r .access_token
}
check() {  # label expected curl-args...
  local label=$1 want=$2; shift 2
  local got=$(curl -s -o /dev/null --max-time 120 -w '%{http_code}' "$@")
  echo "$label: expected $want, got $got"
}
curl -s -o /dev/null --retry 5 --retry-all-errors --max-time 90 $GATEWAY_URL/health
ORDERS=$(token OrdersOnlyWriter); READER=$(token FullAccessReader); WRITER=$(token FullAccessWriter)
O="Authorization: Bearer $ORDERS"; R="Authorization: Bearer $READER"; W="Authorization: Bearer $WRITER"

# Warm up the scale-to-zero apps
curl -s -o /dev/null --max-time 120 $GATEWAY_URL/api/orders -H "$R"
curl -s -o /dev/null --max-time 120 $GATEWAY_URL/api/inventory -H "$R"
sleep 11

PID=$(curl -s --max-time 120 -X POST $GATEWAY_URL/api/inventory -H "$W" -H "$J" \
  -d '{"name":"Mouse","stock":10,"price":9.99}' | jq -r .data.id)
echo "Seeded product id: $PID"

check "Orders-only POST /api/orders"    201 -X POST $GATEWAY_URL/api/orders -H "$O" -H "$J" -d "{\"productId\":$PID,\"quantity\":1}"
check "Orders-only GET /api/inventory"  403 $GATEWAY_URL/api/inventory -H "$O"
check "Reader GET orders"               200 $GATEWAY_URL/api/orders -H "$R"
check "Reader GET inventory"            200 $GATEWAY_URL/api/inventory -H "$R"
check "Reader POST orders"              403 -X POST $GATEWAY_URL/api/orders -H "$R" -H "$J" -d "{\"productId\":$PID,\"quantity\":1}"
check "Order more than stock"           409 -X POST $GATEWAY_URL/api/orders -H "$O" -H "$J" -d "{\"productId\":$PID,\"quantity\":1000}"
check "Public call to reserve"          404 -X POST $GATEWAY_URL/api/inventory/reserve/$PID -H "$W" -H "$J" -d '{"quantity":1}'
check "Public client_credentials"       400 -X POST $GATEWAY_URL/connect/token -d grant_type=client_credentials -d client_id=microservice-a-client -d client_secret=x
check "No token"                        401 $GATEWAY_URL/api/orders

echo -n "Stock after one order (expect 9): "
curl -s $GATEWAY_URL/api/inventory/$PID -H "$R" | jq .data.stock

sleep 11
echo "40 parallel requests, expect a mix of 200 and 429:"
seq 40 | xargs -P10 -I{} curl -s -o /dev/null -w '%{http_code}\n' $GATEWAY_URL/api/orders -H "$R" | sort | uniq -c
