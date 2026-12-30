"""Fast checks for the standalone Kaggle notebooks, without downloads or GPU."""
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).parent


def cells(name):
    notebook = json.loads((ROOT / f"kaggle-{name}.ipynb").read_text(encoding="utf-8"))
    return {c["id"]: "".join(c["source"]) for c in notebook["cells"] if c["cell_type"] == "code"}


class NotebookTests(unittest.TestCase):
    def test_standalone(self):
        for name in ("pronunciation-multitask", "grammar-classification", "grammar-pipeline-evaluation",
                     "grammar-edit-aware", "gec-loss-sweep", "wavlm-loss-sweep"):
            source = cells(name)
            for key, cell in source.items():
                if key != "install":
                    compile(cell, key, "exec")
            self.assertIn("SMOKE = False", source["config"])
            self.assertNotIn("results 2", str(source))

    def test_loss_sweeps_select_before_test(self):
        for name, count in (("gec-loss-sweep", 4), ("wavlm-loss-sweep", 3)):
            with self.subTest(name=name):
                source = cells(name)
                self.assertIn("selected = min(dev_scores, key=dev_scores.get)", source["train"])
                report = json.loads((ROOT / f"{name}.json").read_text(encoding="utf-8"))
                self.assertIs(report["smoke"], False)
                dev = report["dev"]
                self.assertEqual(len(dev), count)
                self.assertEqual(dev.keys(), report["weights"].keys())
                self.assertEqual(dev.keys(), report["test"].keys())
                self.assertEqual(report["selected"], min(dev, key=dev.get))

    def test_edit_weights_and_split(self):
        source = cells("grammar-edit-aware")
        scope = {"EDIT_WEIGHT": 2.0}
        exec(source["alignment"], scope)  # noqa: S102 - local notebook under test
        weights = scope["edit_weights"]
        self.assertEqual(weights([3, 4], [3, 4, 1]), [1, 1, 1])
        self.assertEqual(weights([3, 4], [3, 7, 1]), [1, 2, 1])
        self.assertEqual(weights([3], [3, 7, 1]), [1, 2, 1])
        self.assertEqual(weights([3, 4], [4, 1]), [2, 1])
        self.assertEqual(weights([3, 4], [3, 1]), [1, 2])
        old = json.loads((ROOT / "baseline/kaggle-grammar-finetune.ipynb").read_text(encoding="utf-8"))
        dataset = next(c for c in old["cells"] if c["id"] == "datasets")
        self.assertEqual(source["datasets"], "".join(dataset["source"]))

    def test_multitask_preserves_protocol(self):
        source = cells("pronunciation-multitask")
        old = json.loads(
            (ROOT / "baseline/kaggle-pronunciation-finetune.ipynb").read_text(encoding="utf-8")
        )
        split = next(c for c in old["cells"] if c["id"] == "split")
        self.assertEqual(source["split"], "".join(split["source"]))
        self.assertIn("['accuracy', 'fluency', 'prosodic']", source["config"])
        self.assertNotIn("evaluate(model, 'test')", source["train"])
        self.assertIn("evaluate(best_model, 'test')", source["evaluation"])

    def test_no_conflicting_labels_or_duplicate_sources(self):
        scope = {"norm": lambda s: s.strip()}
        exec(cells("grammar-classification")["labels"], scope)  # noqa: S102 - local notebook under test
        samples = [("A", "a"), ("a", "a"), ("B", "C"), ("b", "c"), ("D", "D")]
        self.assertEqual(scope["examples"](samples), [("B", 1), ("D", 0)])

    def test_detector_and_pipeline_tokenize_words_identically(self):
        import ast
        import re

        for name, key in [("grammar-classification", "train"), ("grammar-pipeline-evaluation", "gate")]:
            tree = ast.parse(cells(name)[key])
            pattern, = [ast.literal_eval(node.value) for node in ast.walk(tree)
                        if isinstance(node, ast.keyword) and node.arg == "token_pattern"]
            self.assertEqual(re.findall(pattern, "She runs."), ["She", "runs", "."])
