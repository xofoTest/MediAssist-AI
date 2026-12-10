"""Local entry point for the MediAssist Flask application."""

import os
from pathlib import Path

from dotenv import load_dotenv
from mediassist import create_app

load_dotenv(Path(__file__).resolve().with_name(".env"))

app = create_app()


if __name__ == "__main__":
    app.run(
        host=os.environ.get("FLASK_HOST", "127.0.0.1"),
        port=int(os.environ.get("PORT", "5000")),
        debug=False,
    )
