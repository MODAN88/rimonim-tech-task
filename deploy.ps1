param()

$minikube = 'C:\Users\USER\AppData\Local\Minikube\bin\minikube.exe'

Write-Host 'Ensuring Minikube is available...'
if (-not (Test-Path $minikube)) {
    throw "Minikube not found at $minikube"
}

Write-Host 'Starting Minikube cluster if needed...'
& $minikube status > $null 2>&1
if ($LASTEXITCODE -ne 0) {
    & $minikube start --driver=docker
}

Write-Host 'Publishing API container...'
dotnet publish ./src/MeterSystem.Api/MeterSystem.Api.csproj -t:PublishContainer -c Release
Write-Host 'Publishing Worker container...'
dotnet publish ./src/MeterSystem.Worker/MeterSystem.Worker.csproj -t:PublishContainer -c Release

Write-Host 'Loading images into Minikube...'
docker save metersystem-api:latest -o metersystem-api.tar
docker save metersystem-worker:latest -o metersystem-worker.tar
& $minikube image load metersystem-api.tar
& $minikube image load metersystem-worker.tar
Remove-Item metersystem-api.tar, metersystem-worker.tar -ErrorAction SilentlyContinue

Write-Host 'Deploying RabbitMQ...'
kubectl apply -f queue/deploy.yaml
Write-Host 'Deploying Postgres...'
kubectl apply -f database/deploy.yaml
Write-Host 'Waiting for Postgres readiness...'
kubectl wait --for=condition=ready pod -l app=postgres --timeout=300s

$postgresPod = kubectl get pod -l app=postgres -o jsonpath='{.items[0].metadata.name}'
Write-Host "Applying database schema to $postgresPod..."
kubectl cp .\database\schema.sql "$($postgresPod):/tmp/schema.sql"
kubectl exec -i $postgresPod -- sh -c 'psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -f /tmp/schema.sql'

Write-Host 'Deploying API...'
kubectl apply -f ./src/MeterSystem.Api/deploy.yaml
Write-Host 'Deploying Worker...'
kubectl apply -f ./src/MeterSystem.Worker/deploy.yaml

Write-Host 'Restarting API deployment to load the updated image...'
kubectl rollout restart deployment/metersystem-api
Write-Host 'Restarting Worker deployment to load the updated image...'
kubectl rollout restart deployment/metersystem-worker

Write-Host 'Waiting for API rollout...'
kubectl rollout status deployment/metersystem-api --timeout=300s
Write-Host 'Waiting for Worker rollout...'
kubectl rollout status deployment/metersystem-worker --timeout=300s

Write-Host 'Deployment completed.'
Write-Host 'To view the API locally, run:'
Write-Host '  kubectl port-forward svc/metersystem-api 8081:80'
Write-Host 'Then open: http://localhost:8081/health'
