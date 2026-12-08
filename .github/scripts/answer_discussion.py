"""Answer an @claude mention in a GitHub Discussion, in the same thread it was asked."""
import json
import os
from pathlib import Path
import sys
from answer_issue import (BOT_HISTORY_CHARS, HISTORY_ENTRIES, HUMAN_HISTORY_CHARS, INSTRUCTIONS, MARKER,
                          clean_history, repository_excerpts)
from mentor_api import AnswerError, ask_claude, has_write_access, request

GRAPHQL = "https://api.github.com/graphql"
BOT_LOGINS = {"github-actions", "github-actions[bot]"}
DISCUSSION_QUERY = """
query($owner: String!, $name: String!, $number: Int!) {
  repository(owner: $owner, name: $name) {
    discussion(number: $number) {
      id
      comments(last: 50) {
        nodes {
          id databaseId body author { login }
          replies(last: 50) { nodes { id databaseId body author { login } } }
        }
      }
    }
  }
}
"""
ADD_COMMENT = """
mutation($discussionId: ID!, $replyToId: ID, $body: String!) {
  addDiscussionComment(input: {discussionId: $discussionId, replyToId: $replyToId, body: $body}) {
    comment { url }
  }
}
"""


def graphql(github, query, variables):
    result = request(GRAPHQL, github, {"query": query, "variables": variables})
    if result.get("errors"):
        raise RuntimeError("GitHub GraphQL error: " + "; ".join(e.get("message", "") for e in result["errors"]))
    return result["data"]


def is_bot(node):
    return (node.get("author") or {}).get("login") in BOT_LOGINS


def main():
    event = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
    actor = event["sender"]["login"]
    owner, name = os.environ["GITHUB_REPOSITORY"].split("/", 1)
    base = f"https://api.github.com/repos/{owner}/{name}"
    github = {"Authorization": "Bearer " + os.environ["GITHUB_TOKEN"], "Accept": "application/vnd.github+json",
              "Content-Type": "application/json", "User-Agent": "steel-ai-mentor"}
    if not has_write_access(base, actor, github):
        print("Only repository collaborators with write access can run the mentor.")
        return
    item = event["discussion"]
    latest = event.get("comment") or item
    data = graphql(github, DISCUSSION_QUERY, {"owner": owner, "name": name, "number": int(item["number"])})
    discussion = data["repository"]["discussion"]
    threads = discussion["comments"]["nodes"]
    everything = threads + [reply for thread in threads for reply in thread["replies"]["nodes"]]
    receipt = f"<!-- event:{latest['id']} -->"
    if any(is_bot(node) and receipt in (node.get("body") or "") for node in everything):
        print("This event already has an answer.")
        return

    # Discussions nest one level deep. Answer a new discussion at the top, a top-level
    # comment as a reply under it, and a reply in the thread it belongs to.
    reply_to, conversation = None, []
    comment = event.get("comment")
    if comment:
        thread_id = comment.get("parent_id") or comment["id"]
        thread = next((t for t in threads if t["databaseId"] == thread_id), None)
        if thread:
            reply_to = thread["id"]
            conversation = [thread] + thread["replies"]["nodes"]
        else:
            reply_to = comment.get("node_id") if not comment.get("parent_id") else None
            conversation = threads
    history = []
    for node in sorted(conversation, key=lambda n: n["databaseId"] or 0):
        if comment and node["databaseId"] >= comment["id"]:
            continue
        body = (node.get("body") or "").strip()
        if is_bot(node) and MARKER not in body:
            continue
        if body.lower() == "@claude":
            continue
        history.append(clean_history(body, BOT_HISTORY_CHARS if MARKER in body else HUMAN_HISTORY_CHARS))

    context = {"title": item["title"], "original_question": (item.get("body") or "")[:4500],
               "recent_conversation": history[-HISTORY_ENTRIES:], "latest_message": (latest.get("body") or "")[:4500]}
    question = item["title"] + " " + context["original_question"] + " " + context["latest_message"]
    context["repository_excerpts"] = repository_excerpts(question)
    instructions = Path("CLAUDE.md").read_text(encoding="utf-8-sig") + INSTRUCTIONS

    def post(body):
        result = graphql(github, ADD_COMMENT, {"discussionId": discussion["id"], "replyToId": reply_to, "body": body})
        return result["addDiscussionComment"]["comment"]["url"]

    try:
        answer = ask_claude(instructions, context)
    except AnswerError as exc:
        post(f"{MARKER}\n<!-- event-failed:{latest['id']} -->\n**Claude mentor**\n\n"
             "I couldn't answer this one just now. Mention `@claude` again in a few minutes.")
        sys.exit(f"No answer posted: {exc.args[0]}")
    print("Posted Claude's reply:", post(f"{MARKER}\n{receipt}\n**Claude mentor**\n\n{answer}"))


if __name__ == "__main__":
    main()
