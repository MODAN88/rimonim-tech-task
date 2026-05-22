# Meter Readings Backend System

This repository contains a backend system for collecting and processing meter readings using ASP.NET Core, PostgreSQL, RabbitMQ, and Kubernetes.

## Project Structure

- `src/MeterSystem.Api`: ASP.NET Core Web API service that receives meter readings and publishes them to RabbitMQ.
- `src/MeterSystem.Worker`: Background worker service that consumes RabbitMQ messages and stores readings in PostgreSQL.
- `src/MeterSystem.Shared`: Shared models and DTOs used by both services.
- `database/deploy.yaml`: PostgreSQL Kubernetes deployment and service.
- `queue/deploy.yaml`: RabbitMQ Kubernetes deployment and service.
- `src/MeterSystem.Api/deploy.yaml`: API Kubernetes deployment and NodePort service.
- `src/MeterSystem.Worker/deploy.yaml`: Worker Kubernetes deployment.
- `deploy.ps1`: Windows deployment script for building containers, loading images into Minikube, and applying Kubernetes manifests.
- `deploy.sh`: Bash deployment script for Linux/macOS environments.
- `task.sln`: Standard solution file for the workspace.

## Summary

The system uses an asynchronous architecture:

1. Client submits readings to the API.
2. The API validates the request and publishes meter readings to RabbitMQ.
3. The API responds with `202 Accepted` immediately.
4. The Worker processes messages from RabbitMQ and persists them in PostgreSQL.
5. PostgreSQL stores both meter records and meter readings.

The API exposes a health check endpoint at `/health`.

## Prerequisites

- .NET 10 SDK
- Docker
- Minikube
- kubectl
- PowerShell (Windows) or Bash (Linux/macOS)

## Recommended Setup

Open `task.sln` in Visual Studio Code or another .NET IDE.

## Clean Build and Deployment

### Windows (PowerShell)

```powershell
cd C:\Users\USER\.vscode\task

dotnet clean task.sln

dotnet restore task.sln

dotnet build task.sln -c Release

powershell -ExecutionPolicy Bypass -File .\deploy.ps1
```

### Linux / macOS (Bash)

```bash
cd /path/to/workspace

dotnet clean task.sln

dotnet restore task.sln

dotnet build task.sln -c Release

bash deploy.sh
```

## Deployment Behavior

The deployment script will:

- Ensure Minikube is running
- Build the API and Worker container images
- Load the images into Minikube
- Apply RabbitMQ and PostgreSQL manifests
- Initialize the PostgreSQL schema
- Apply the API and Worker Kubernetes manifests

## Verify Deployment

### Kubernetes status

```bash
kubectl get pods -A
kubectl get services
kubectl get deployments
```

### API access

Use the API service NodePort or port-forward it locally.

#### Local port-forward

```powershell
kubectl port-forward svc/metersystem-api 8081:80
```

Then browse or curl:

```bash
curl http://localhost:8081/health
```

#### NodePort

```bash
minikube service metersystem-api --url
```

Then use the returned URL to call `/health` or `/api/readings`.

## Example API Request

```bash
API_URL=$(minikube service metersystem-api --url)

curl -X POST "$API_URL/api/readings" \
  -H "Content-Type: application/json" \
  -d '{
    "meter_number": 12345,
    "readings": {
      "2026-03-18T10:15:00Z": 1234.56,
      "2026-03-18T10:00:00Z": 1234.51
    }
  }'
```

## Quick Health Verification

```bash
kubectl run health-check --rm -i --restart=Never --image=curlimages/curl --command -- sh -c "curl -fsS http://metersystem-api:80/health"
```

## Notes for Submission

- The repository includes a working deployment script for Windows: `deploy.ps1`.
- A standard solution file exists: `task.sln`.
- The deployment is configured for local Minikube with Kubernetes manifests in the `src/*/deploy.yaml` folders.
- The API service uses `NodePort` on port `32465` in Minikube.
