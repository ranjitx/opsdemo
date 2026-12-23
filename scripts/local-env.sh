# Creates .env (ignored by Git) with random local secrets. Run once from the repository root.
if [ ! -f .env ]; then
  cat > .env <<EOT
export JWT_KEY=$(openssl rand -hex 32)
export LAB_KEY=$(openssl rand -hex 8)
export CLIENT_SECRET=$(openssl rand -hex 32)
EOT
fi
grep LAB_KEY .env
