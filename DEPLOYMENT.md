# ERP-IMS Deployment & CI/CD Runbook

## 1. Architecture Overview
- **Application**: .NET 8.0 Web App (`IMS.Web/IMS.Web.csproj`)
- **Container Registry**: Amazon ECR (`855017015920.dkr.ecr.ap-south-1.amazonaws.com/erp/erp-ims-service`) in `ap-south-1`
- **Compute**: AWS EC2 (`ubuntu@15.206.125.14`), deploy directory `/home/ubuntu`
- **Database**: SQL Server 2022 (`ims-db` container, host port `1434` → container port `1433`)
- **CI/CD**: GitHub Actions (`.github/workflows/ci-cd.yml`) triggered on `push` / `pull_request` to `main`

---

## 2. Repository Files
| File | Purpose |
| :--- | :--- |
| `.github/workflows/ci-cd.yml` | Builds & publishes `IMS.Web`, pushes Docker image to ECR, and deploys via SSH to EC2 |
| `Dockerfile` | Multi-stage .NET 8 SDK/ASP.NET build for `IMS.Web` |
| `docker-compose.yml` | Compose definition for `ims-app` (port `81:8080`) and `ims-db` (port `1434:1433`) |
| `docker-compose.prod.yml` | Production Compose template |
| `.env` | Server-only environment config (never commit to Git) |

---

## 3. GitHub Configuration
### Environment
- Create **Settings → Environments → `production`**

### Repository / Environment Secrets
| Secret | Value |
| :--- | :--- |
| `AWS_ACCESS_KEY_ID` | IAM user key with `AmazonEC2ContainerRegistryPowerUser` |
| `AWS_SECRET_ACCESS_KEY` | IAM user secret key |
| `DEPLOY_HOST` | `15.206.125.14` |
| `DEPLOY_USER` | `ubuntu` |
| `DEPLOY_SSH_KEY` | Full contents of your EC2 `.pem` private key |
| `DEPLOY_PATH` | `/home/ubuntu` |

---

## 4. EC2 Server Setup
1. **SSH into EC2**:
   ```bash
   ssh -i /path/to/your-key.pem ubuntu@15.206.125.14
   ```
2. **Configure AWS CLI** (for ECR pull):
   ```bash
   aws configure
   # Region: ap-south-1
   # Output: json
   aws sts get-caller-identity
   ```
3. **Create `/home/ubuntu/.env`**:
   ```env
   AWS_REGION=ap-south-1
   ECR_ACCOUNT_ID=855017015920
   IMS_IMAGE=855017015920.dkr.ecr.ap-south-1.amazonaws.com/erp/erp-ims-service:latest
   IMS_HTTP_PORT=81
   MSSQL_SA_PASSWORD=<StrongPassword!123>
   ```
4. **EC2 Security Group Inbound Rules**:
   - `22` (SSH) — My IP
   - `81` (Custom TCP, App HTTP) — `0.0.0.0/0`
   - `1434` (Custom TCP, MSSQL) — My IP

---

## 5. Operations & Verification Commands
```bash
# Check running containers
docker compose -f docker-compose.yml ps

# View application logs
docker compose -f docker-compose.yml logs -n 50 ims-app

# View database logs
docker compose -f docker-compose.yml logs -n 50 ims-db

# Test HTTP locally on EC2
curl -I http://localhost:81

# Recreate containers (e.g., after .env change)
docker compose -f docker-compose.yml down
docker compose -f docker-compose.yml up -d
```

- **App URL**: `http://15.206.125.14:81`
- **MSSQL (SSMS / Azure Data Studio)**: Server `15.206.125.14,1434`, Login `sa`, Password `<MSSQL_SA_PASSWORD>`

---

## 6. Troubleshooting Notes
- **`MSB3202: IMS.Tests.csproj not found`**: `erp-ims.sln` references a missing test project; `ci-cd.yml` and `Dockerfile` target `IMS.Web/IMS.Web.csproj` directly.
- **`Error: missing server host`**: Ensure `DEPLOY_HOST` is added under GitHub **Secrets** (not Variables).
- **`Unable to set system administrator password`**: `MSSQL_SA_PASSWORD` must be at least 8 characters with uppercase, lowercase, digits, and a symbol. If initialization failed, run `docker compose -f docker-compose.yml down -v` and `up -d`.

---

## 7. Nginx & SSL (Certbot) Setup (`https://ims.fastteamdev.space`)
1. **DNS**: Point an `A` record for `ims.fastteamdev.space` to `15.206.125.14`.
2. **EC2 Security Group**: Allow inbound **HTTP (`80`)** and **HTTPS (`443`)** from `0.0.0.0/0` (once verified, you can remove port `81`).
3. **Install Nginx & Certbot on EC2**:
   ```bash
   sudo apt update
   sudo apt install -y nginx certbot python3-certbot-nginx
   ```
4. **Create Nginx config** (`/etc/nginx/sites-available/ims.fastteamdev.space`):
   ```nginx
   server {
       listen 80;
       server_name ims.fastteamdev.space;

       location / {
           proxy_pass http://127.0.0.1:81;
           proxy_http_version 1.1;
           proxy_set_header Upgrade $http_upgrade;
           proxy_set_header Connection keep-alive;
           proxy_set_header Host $host;
           proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
           proxy_set_header X-Forwarded-Proto $scheme;
       }
   }
   ```
5. **Enable site & reload Nginx**:
   ```bash
   sudo ln -s /etc/nginx/sites-available/ims.fastteamdev.space /etc/nginx/sites-enabled/
   sudo nginx -t
   sudo systemctl reload nginx
   ```
6. **Issue SSL certificate & enable HTTPS redirect**:
   ```bash
   sudo certbot --nginx -d ims.fastteamdev.space
   ```
   *(Certbot automatically configures HTTPS and redirects HTTP → HTTPS.)*
