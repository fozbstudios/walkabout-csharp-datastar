# Function to notify user (sound + message)
function Notify-InputRequired {
    Write-Host "`n*** INPUT REQUIRED ***" -ForegroundColor Yellow
    [console]::beep(1000, 500)
}

# Build + package steps
# podman rmi walkabout:prod 
podman buildx build -f Dockerfile.prod --platform linux/arm64 -t walkabout:prod --load . 

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed. Exiting." -ForegroundColor Red
    exit 1
}

podman image inspect walkabout:prod --format '{{.Os}}/{{.Architecture}}'
podman save walkabout:prod -o walkabout-prod.tar

Compress-Archive -Path .\walkabout-prod.tar, .\runOnProd.sh -DestinationPath .\Walkabout.zip -Force

# Loop until successful SCP + SSH
while ($true) {

    Notify-InputRequired
    $deployhost = Read-Host "host"

    Notify-InputRequired
    $deployuser = Read-Host "username"

    Write-Host "`nUploading archive..." -ForegroundColor Cyan
    scp "Walkabout.zip" "${deployuser}@${deployhost}:~/"

    if ($LASTEXITCODE -ne 0) {
        Write-Host "SCP failed. Please re-enter host and username." -ForegroundColor Red
        continue
    }

    Write-Host "`nConnecting via SSH..." -ForegroundColor Cyan
    ssh "${deployuser}@${deployhost}"

    if ($LASTEXITCODE -ne 0) {
        Write-Host "SSH connection failed. Please try again." -ForegroundColor Red
        continue
    }

    Write-Host "`nDeployment completed successfully." -ForegroundColor Green
    break
}