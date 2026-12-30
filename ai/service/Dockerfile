FROM python:3.12-slim-bookworm
ENV PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1 HF_HUB_OFFLINE=1 HOME=/tmp OMP_NUM_THREADS=2 MKL_NUM_THREADS=2
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends libgomp1 && rm -rf /var/lib/apt/lists/*
COPY requirements.txt .
RUN python -m pip install --no-cache-dir --only-binary=:all: \
    'https://download-r2.pytorch.org/whl/cpu/torch-2.15.0%2Bcpu-cp312-cp312-manylinux_2_28_x86_64.whl#sha256=0955c7e3446326293f48af18fad67872fa31dee5a36a87690eb9e5be8b465be3' \
    sentencepiece==0.2.3 ctranslate2==4.8.5 -r requirements.txt && python -m pip check
COPY inference.py main.py ./
USER 10001:10001
CMD ["python","-m","uvicorn","main:app","--host","127.0.0.1","--port","8011","--workers","1","--no-access-log","--no-proxy-headers"]
