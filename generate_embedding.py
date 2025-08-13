import torch
import torchvision.transforms as transforms
from torchvision import models
from PIL import Image
import sys

# Load ResNet18
model = models.resnet18(weights=models.ResNet18_Weights.DEFAULT)
model.eval()

# Remove final classification layer (fc layer) -> outputs 512-d vector
model = torch.nn.Sequential(*(list(model.children())[:-1]))

# Transform pipeline
transform = transforms.Compose([
    transforms.Resize(256),
    transforms.CenterCrop(224),
    transforms.ToTensor(),
    transforms.Normalize(
        mean=[0.485, 0.456, 0.406],
        std=[0.229, 0.224, 0.225]
    )
])

# Load image path from CLI
image_path = sys.argv[1]
img = Image.open(image_path).convert("RGB")
img_t = transform(img).unsqueeze(0)

# Extract embedding (already 512-d)
with torch.no_grad():
    embedding_512 = model(img_t).flatten().numpy()

# Print space-separated vector
print(" ".join(map(str, embedding_512)))
