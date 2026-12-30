
# Chapter 1 — Scalable E-commerce Architecture

**Project:** BMM-System-Design-Lab  
**Status:** Proposed design (not implemented or load-tested)  
**Scope:** An original e-commerce prototype for learning scalable web architectures.

## 1. Objectives and assumptions

- Support authentication, product browsing, order placement and asynchronous order processing.
- Scale application and worker instances independently.
- Reduce repeated database reads, support global static-content delivery, and recover from component failures.
- Treat 1 million registered users as a design goal, not as concurrent users or a verified capacity. Actual throughput depends on traffic patterns, workload, hardware and measurements.

## 2. Target architecture

The following architecture illustrates how the prototype could evolve toward a highly available production service.

```mermaid
flowchart TB
    U["Web / Mobile Clients"]
    DNS["DNS"]
    CDN["CDN"]
    STATIC["Static Asset Origin"]
    EDGE["Highly Available Load Balancer<br/>TLS and Rate Limiting"]

    U -. "Resolve domain" .-> DNS
    U -->|"Static content"| CDN
    CDN -->|"Cache miss"| STATIC
    U -->|"API requests"| EDGE

    subgraph DC["Primary Region"]
        direction TB
        EDGE --> A1["API Instance 1"]
        EDGE --> A2["API Instance 2"]
        EDGE --> AN["API Instance N"]
        A1 ~~~ A2
        A2 ~~~ AN
        A1 --> DATA["Data Access and Shard Routing<br/>Logical application layer"]
        A2 --> DATA
        AN --> DATA

        DATA -->|"Cache-aside lookup / invalidation"| CACHE["Redis Cache<br/>Replicas and failover"]
        DATA -->|"Sessions, if needed"| SESS["Shared Session Store<br/>Replicas and failover"]
        DATA -->|"Writes / fresh reads"| SHARD["Shard Router"]
        DATA -->|"Stale-tolerant reads"| READ["Read Routing"]

        subgraph STORE["Relational Data Tier"]
            direction LR
            SHARD --> P1[("Shard 1 Primary")]
            SHARD --> P2[("Shard 2 Primary")]
            P1 -->|"Replication"| R1[("Shard 1 Replica")]
            P2 -->|"Replication"| R2[("Shard 2 Replica")]
            READ --> R1
            READ --> R2
        end

        P1 -->|"Committed outbox events"| RELAY["Outbox Relay"]
        P2 -->|"Committed outbox events"| RELAY
        RELAY -->|"Publish with confirmation"| Q["Durable Message Broker<br/>Redundant nodes"]
        Q --> W1["Order Worker 1"]
        Q --> W2["Order Worker N"]
        W1 -->|"Idempotent status updates"| SHARD
        W2 -->|"Idempotent status updates"| SHARD
        Q -. "Failed messages after retries" .-> DLQ["Dead-letter Queue"]
    end

    OBS["Observability<br/>Logs, Metrics, Traces, Alerts"]
    DR["Disaster Recovery Region<br/>Backups, recovery and failover plan"]
    DATA -. "Telemetry" .-> OBS
    Q -. "Telemetry" .-> OBS
    W1 -. "Telemetry" .-> OBS
    W2 -. "Telemetry" .-> OBS
    P1 -. "Backups / recovery replication" .-> DR
    P2 -. "Backups / recovery replication" .-> DR

    classDef edge fill:#dbeafe,stroke:#2563eb,color:#172554
    classDef app fill:#e0e7ff,stroke:#4f46e5,color:#1e1b4b
    classDef data fill:#dcfce7,stroke:#16a34a,color:#14532d
    classDef queue fill:#fef3c7,stroke:#d97706,color:#78350f
    class U,DNS,CDN,STATIC,EDGE edge
    class A1,A2,AN,DATA,SHARD,READ app
    class CACHE,SESS,P1,P2,R1,R2 data
    class RELAY,Q,W1,W2,DLQ queue
```

The routing boxes represent logical responsibilities rather than mandatory separate network services. Replicas, failover and the recovery region are target capabilities, not guarantees of zero downtime or zero data loss.

## 3. How requests flow

| Operation | Flow |
|---|---|
| Static assets | Client → CDN → asset origin on a cache miss |
| Authentication | Load balancer → API → authentication and session mechanism |
| Product browsing | API → Redis; on a cache miss, read database and cache result |
| Order placement | API → shard primary; commit order and outbox event in one transaction |
| Order processing | Outbox relay → durable broker → worker → idempotent database update |
| Reporting | Read replica when stale results are acceptable |
| Fresh order status | Read primary (or enforce read-your-writes consistency) |

The cache is invalidated after a product change commits, with a bounded TTL and retry or reconciliation strategy. Workers acknowledge messages only after their durable updates succeed. A duplicate delivery must not create or process the same order twice.

## 4. Practical lab architecture

For Chapter 1, use one local Docker Compose deployment. This demonstrates the important patterns without requiring global infrastructure.

```mermaid
flowchart TB
    U["Client / k6"] --> LB["Nginx"]

    subgraph LAB["Docker Compose — local prototype"]
        direction TB
        LB --> A["ASP.NET Core API 1"]
        LB --> B["ASP.NET Core API 2"]
        A --> C["Redis<br/>Product cache"]
        B --> C
        A --> DB[("PostgreSQL<br/>Orders, products, outbox")]
        B --> DB
        DB --> R["Outbox Relay"]
        R --> Q["RabbitMQ"]
        Q --> W[".NET Worker"]
        W --> DB
        Q -. "Failed messages" .-> D["Dead-letter Queue"]
    end

    A -. "Logs / health" .-> O["Diagnostics"]
    B -. "Logs / health" .-> O
    W -. "Logs" .-> O
```

The API instances and Nginx also run in the Compose deployment. Begin with a single worker and add a second to test independent scaling. Authentication can use validated signed tokens or a shared session store; no per-instance session dependency should be introduced.

| Target capability | Chapter 1 prototype |
|---|---|
| Global DNS, CDN and TLS edge | Document only; local HTTP |
| Highly available load balancer | One Nginx instance, two API instances |
| Distributed cache | Single Redis instance |
| Sharded relational data | Single PostgreSQL instance; sharding exercise later |
| Read replicas and automated failover | Document only |
| Durable messaging | RabbitMQ with persistent volumes and durable messages |
| Asynchronous jobs | .NET worker, retries and idempotent status updates |
| Reliable publishing | Transactional outbox and relay |
| Multi-region disaster recovery | Document only |
| Observability | Structured logs, health checks and basic load measurements |

A NoSQL database is not required for the initial e-commerce workload. Add one later only when access patterns or scale justify it.

## 5. Initial validation plan

- Confirm requests reach both API instances through Nginx.
- Observe cache hits and misses; update a product and verify cache invalidation.
- Place an order and confirm its status changes through the asynchronous worker.
- Deliver the same message more than once and verify the business effect occurs once.
- Stop one API instance and verify the other can serve requests.
- Stop the worker, enqueue work, restart it and observe recovery.
- Measure throughput and latency with k6; record actual results and limitations.

The local lab is not a production deployment and does not prove that the system can handle one million users.

## 6. Key architecture decisions

- Prefer stateless APIs and horizontal scaling.
- Use a relational database as the authoritative source for transactional orders.
- Treat Redis as an acceleration layer, not the authoritative order store.
- Use durable asynchronous messaging, bounded retries and idempotent processing.
- Add replicas and shards only when measured workload and resilience requirements justify them.
- Keep authentication, cache invalidation, message failure and database recovery explicit.

