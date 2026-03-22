#!/bin/bash
set -e

# -------------------------------
# Configuration
# -------------------------------
IMAGE_TAR="walkabout-prod.tar"
IMAGE_NAME="walkabout:prod"
POD_NAME="walkabout-pod"
CONTAINER_NAME="walkabout"
APP_PORT=5001

# -------------------------------
# Get Tailscale IP
# -------------------------------
TAILSCALE_IP=$(tailscale ip -4)
if [[ -z "$TAILSCALE_IP" ]]; then
    echo "Error: Could not determine Tailscale IP. Is Tailscale running?"
    exit 1
fi

echo "Using Tailscale IP: $TAILSCALE_IP"

# -------------------------------
# Load image
# -------------------------------
echo "Loading image from $IMAGE_TAR..."
podman load -i "$IMAGE_TAR"

# -------------------------------
# Remove existing pod & container if present
# -------------------------------
if podman pod exists $POD_NAME; then
    echo "Removing existing pod $POD_NAME..."
    podman pod rm -f $POD_NAME
fi

# -------------------------------
# Create pod bound to Tailscale IP
# -------------------------------
echo "Creating pod $POD_NAME bound to $TAILSCALE_IP:$APP_PORT..."
podman pod create \
    --name $POD_NAME \
    -p $TAILSCALE_IP:$APP_PORT:$APP_PORT

# -------------------------------
# Run container inside pod
# -------------------------------
echo "Running container $CONTAINER_NAME inside pod..."
podman run -d \
    --name $CONTAINER_NAME \
    --pod $POD_NAME \
    --restart=always \
    $IMAGE_NAME

# -------------------------------
# Generate systemd service for auto-start
# -------------------------------
echo "Generating systemd units..."
podman generate systemd --name $POD_NAME --files --new

echo "Moving systemd units to /etc/systemd/system/..."
sudo mv pod-$POD_NAME.service container-$CONTAINER_NAME.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable pod-$POD_NAME.service
sudo systemctl start pod-$POD_NAME.service

echo "Deployment complete!"
echo "App is accessible only on Tailscale IP $TAILSCALE_IP:$APP_PORT"