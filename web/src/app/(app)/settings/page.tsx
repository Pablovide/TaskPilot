import { redirect } from "next/navigation";

/** Project settings belong to a project (G11): the old placeholder route sends you to the project list. */
export default function SettingsPage() {
  redirect("/projects");
}
