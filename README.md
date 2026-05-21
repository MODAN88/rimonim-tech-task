# Meter Readings Backend System

A scalable, asynchronous backend system for receiving and processing meter readings using ASP.NET Core, PostgreSQL, RabbitMQ, and Kubernetes.

## Architecture Overview

### Components

- **API Service** (`MeterSystem.Api`): ASP.NET Core Web API for receiving meter readings
- **Worker Service** (`MeterSystem.Worker`): Background worker processing readings asynchronously
- **Database**: PostgreSQL with schema for meters and readings
- **Message Queue**: RabbitMQ for decoupling API and worker
- **Infrastructure**: Kubernetes manifests for local deployment with Minikube

### Flow

1. Client sends meter readings to `POST /api/readings`
2. API validates and publishes message to RabbitMQ queue
3. API responds with `202 Accepted` immediately
4. Worker consumes messages from queue
5. Worker creates meter if needed and inserts readings into PostgreSQL
6. Idempotency ensures duplicate readings (same meter_id, value_at) are ignored

## Prerequisites

- .NET 10.0 SDK
- Minikube (for Kubernetes)
- Docker (for building images)
- kubectl command-line tool

## Setup Instructions

### 1. Install Minikube and Start Cluster

```bash
# Start Minikube
minikube start --driver=docker

# Verify it's running
kubectl cluster-info
```

### 2. Build and Deploy

```bash
# From the workspace root
bash deploy.sh
```

This script will:
- Pull required Docker images (PostgreSQL, RabbitMQ)
- Deploy RabbitMQ to Kubernetes
- Deploy PostgreSQL and initialize the schema
- Build and deploy the API service
- Build and deploy the Worker service

### 3. Verify Deployment

```bash
# Check all deployments
kubectl get deployments

# Check pods
kubectl get pods

# Check services
kubectl get services

# View logs
kubectl logs -l app=metersystem-api
kubectl logs -l app=metersystem-worker
```

## API Usage

### Health Check

```bash
# Get service IP (use LoadBalancer IP or minikube service)
minikube service metersystem-api --url

# Check health
curl http://<API_URL>/health
```

### Post Readings

**Endpoint**: `POST /api/readings`

**Request Body**:
```json
{
  "meter_number": 12345,
  "readings": {
    "2026-03-18T10:15:00Z": 1234.56,
    "2026-03-18T10:00:00Z": 1234.51
  }
}
```

**Success Response**: `202 Accepted`

**Error Response**: `400 Bad Request` with error message

**Example**:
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

## Testing

### Manual Testing

1. **Submit readings**:
```bash
API_URL=$(minikube service metersystem-api --url)

curl -X POST "$API_URL/api/readings" \
  -H "Content-Type: application/json" \
  -d '{
    "meter_number": 54321,
    "readings": {
      "2026-03-18T10:15:00Z": 500.0,
      "2026-03-18T10:00:00Z": 499.5
    }
  }'
```

2. **Verify in database**:
```bash
# Get PostgreSQL pod name
POSTGRES_POD=$(kubectl get pod -l app=postgres -o jsonpath='{.items[0].metadata.name}')

# Connect to database
kubectl exec -it $POSTGRES_POD -- psql -U postgres -d meters

# Check meters table
SELECT * FROM meters;

# Check readings table
SELECT * FROM meter_readings;

# Exit psql
\q
```

### Testing Idempotency

Submit the same reading twice and verify that only one entry exists:

```bash
API_URL=$(minikube service metersystem-api --url)

curl -X POST "$API_URL/api/readings" \
  -H "Content-Type: application/json" \
  -d '{
    "meter_number": 99999,
    "readings": {
      "2026-03-18T10:00:00Z": 1000.0
    }
  }'

# Send again
curl -X POST "$API_URL/api/readings" \
  -H "Content-Type: application/json" \
  -d '{
    "meter_number": 99999,
    "readings": {
      "2026-03-18T10:00:00Z": 1000.0
    }
  }'

# Verify only one entry in database
POSTGRES_POD=$(kubectl get pod -l app=postgres -o jsonpath='{.items[0].metadata.name}')
kubectl exec -it $POSTGRES_POD -- psql -U postgres -d meters -c "SELECT COUNT(*) FROM meter_readings WHERE meter_number = 99999;"
```

## Troubleshooting

### Check Service Status

```bash
# Check all resources
kubectl get all

# Describe a specific deployment
kubectl describe deployment metersystem-api
kubectl describe deployment metersystem-worker

# View logs
kubectl logs deployment/metersystem-api
kubectl logs deployment/metersystem-worker
```

### Database Connection Issues

```bash
# Check PostgreSQL pod logs
POSTGRES_POD=$(kubectl get pod -l app=postgres -o jsonpath='{.items[0].metadata.name}')
kubectl logs $POSTGRES_POD
```

### Queue Connection Issues

```bash
# Check RabbitMQ pod logs
RABBITMQ_POD=$(kubectl get pod -l app=rabbitmq -o jsonpath='{.items[0].metadata.name}')
kubectl logs $RABBITMQ_POD
```

### Access RabbitMQ Management Console

```bash
# Get RabbitMQ service details
kubectl port-forward service/rabbitmq 15672:15672

# Open browser to http://localhost:15672
# Username: guest
# Password: guest
```

## Database Schema

### Tables

**meters**
- `meter_id` (BIGINT, PK): Auto-generated unique identifier
- `meter_number` (BIGINT, UNIQUE): Customer-provided meter number

**meter_readings**
- `meter_id` (BIGINT, FK): Reference to meters table
- `value_at` (TIMESTAMPTZ): Timestamp of the reading
- `value` (NUMERIC): Reading value
- `received_at_utc` (TIMESTAMPTZ): Server timestamp when received
- **Primary Key**: (meter_id, value_at) - ensures idempotency

## Key Features

### Idempotency

The system guarantees idempotent reads using a composite primary key on `(meter_id, value_at)`. When duplicate readings arrive:
- The first reading for a given meter and timestamp is kept
- Later duplicates are silently ignored (using `ON CONFLICT DO NOTHING`)

### Asynchronous Processing

- API accepts requests and publishes to queue immediately
- Returns `202 Accepted` without waiting for processing
- Worker processes messages independently
- Failed messages are nacked and requeued

### Message Queue

- **Exchange**: `meter-readings-exchange` (Direct)
- **Queue**: `meter-readings`
- **Routing Key**: `readings`
- **Durability**: Messages and queues survive broker restarts
- **Auto-acknowledge**: Disabled for reliability

## Configuration

### API Configuration

Set via environment variables or `appsettings.json`:
- `ConnectionStrings:Postgres`: PostgreSQL connection string
- `RabbitMQ:Host`: RabbitMQ hostname

### Worker Configuration

Same as API.

### Kubernetes

Configuration is injected via environment variables in deployment manifests:
- `src/MeterSystem.Api/deploy.yaml`
- `src/MeterSystem.Worker/deploy.yaml`

## Project Structure

```
├── src/
│   ├── MeterSystem.Api/
│   │   ├── src/
│   │   │   ├── Program.cs
│   │   │   └── Services/
│   │   │       ├── IReadingsService.cs
│   │   │       └── IQueuePublisher.cs
│   │   ├── MeterSystem.Api.csproj
│   │   └── deploy.yaml
│   ├── MeterSystem.Worker/
│   │   ├── src/
│   │   │   ├── Program.cs
│   │   │   └── Services/
│   │   │       ├── IReadingsProcessor.cs
│   │   │       └── ReadingsConsumerService.cs
│   │   ├── MeterSystem.Worker.csproj
│   │   └── deploy.yaml
│   └── MeterSystem.Shared/
│       ├── src/
│       │   ├── Models/
│       │   │   ├── MeterData.cs
│       │   │   └── ReadingsRequest.cs
│       │   └── Services/
│       │       └── IDbConnectionFactory.cs
│       └── MeterSystem.Shared.csproj
├── database/
│   ├── schema.sql
│   └── deploy.yaml
├── queue/
│   └── deploy.yaml
├── deploy.sh
├── global.json
└── README.md
```

## Technology Stack

- **Framework**: ASP.NET Core 10.0
- **Language**: C#
- **Database**: PostgreSQL 18
- **Message Queue**: RabbitMQ 3
- **Kubernetes**: Local Minikube
- **Data Access**: Dapper (lightweight ORM)
- **Serialization**: System.Text.Json

## Design Decisions

### Why Dapper?

- Lightweight and minimal overhead
- Raw SQL control with type safety
- Avoids Entity Framework complexity
- Ideal for this use case with simple queries

### Why RabbitMQ?

- Industry-standard message broker
- Reliable delivery with persistence
- Simple setup with Docker
- Built-in management console

### Idempotency via Database

- Uses PostgreSQL composite primary key
- `ON CONFLICT DO NOTHING` pattern
- Simple and reliable
- No separate deduplication service needed

### Kubernetes Configuration

- Minimal manifests for local Minikube
- LoadBalancer for API (accessible from host)
- ClusterIP for internal services
- Environment variables for configuration

## Future Improvements

- **Raw Readings Endpoint**: Binary protobuf support (mentioned as optional in requirements)
- **Enhanced Health Checks**: Database and queue connectivity checks
- **Metrics**: Prometheus metrics for monitoring
- **Distributed Tracing**: OpenTelemetry integration
- **Graceful Shutdown**: Proper cleanup of connections
- **Persistence**: PostgreSQL and RabbitMQ persistence for production
- **Rate Limiting**: API rate limiting per meter
- **Batch Optimization**: Database batch inserts for performance

## Git History

The implementation is structured with logical, meaningful commits:

1. **Initial setup**: Project structure and dependencies
2. **API implementation**: Endpoints and validation
3. **Queue integration**: RabbitMQ publishing
4. **Worker implementation**: Message consumer and processor
5. **Database operations**: Schema and queries
6. **Kubernetes manifests**: Complete deployment configuration
7. **Documentation**: README and inline comments

View the commit history:
```bash
git log --oneline
```

## License

This is a demonstration project for an interview task.
