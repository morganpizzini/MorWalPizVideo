import { useState } from "react";
import type { AnyAnswer, AnyQuestion, CustomForm } from "@morwalpizvideo/models";
import { AnswerType } from "@morwalpizvideo/models";
import {
  CustomFormQuestions,
  emptyFormAnswer,
} from "./CustomFormQuestions.js";

export interface CustomFormRendererProps {
  form: CustomForm;
  onSubmit: (
    answers: AnyAnswer[],
    recaptchaToken: string | null,
  ) => Promise<void>;
  getRecaptchaToken: () => Promise<string | null>;
}

export function CustomFormRenderer({
  form,
  onSubmit,
  getRecaptchaToken,
}: CustomFormRendererProps) {
  const [answers, setAnswers] = useState<Record<string, AnyAnswer>>({});
  const [error, setError] = useState<string | null>(null);
  const [submitted, setSubmitted] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const updateAnswer = (question: AnyQuestion, answer: AnyAnswer) =>
    setAnswers((previous) => ({ ...previous, [question.questionId]: answer }));

  const submit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const orderedAnswers = form.questions
      .slice()
      .sort((left: AnyQuestion, right: AnyQuestion) => left.order - right.order)
      .map(
        (question: AnyQuestion) =>
          answers[question.questionId] ?? emptyFormAnswer(question),
      );
    const unanswered = form.questions.find((question: AnyQuestion) => {
      const answer = orderedAnswers.find(
        (item: AnyAnswer) => item.questionId === question.questionId,
      )!;
      if (!question.isRequired) return false;
      if (answer.answerType === AnswerType.Open)
        return !answer.textResponse.trim();
      if (answer.answerType === AnswerType.MultipleChoice)
        return answer.selectedOptionIds.length === 0;
      if (answer.answerType === AnswerType.Boolean) return false;
      if (answer.answerType === AnswerType.Email) return !answer.email.trim();
      return !answer.selectedOptionId;
    });
    if (unanswered) {
      setError(
        `Please answer the required question: "${unanswered.questionText}"`,
      );
      return;
    }

    setSubmitting(true);
    setError(null);
    try {
      const recaptchaToken = await getRecaptchaToken();
      await onSubmit(orderedAnswers, recaptchaToken);
      setSubmitted(true);
    } catch (submissionError) {
      setError(
        submissionError instanceof Error
          ? submissionError.message
          : "Failed to submit form.",
      );
    } finally {
      setSubmitting(false);
    }
  };

  if (submitted)
    return (
      <div className="alert alert-success" role="status">
        Your response has been submitted successfully.
      </div>
    );

  return (
    <form onSubmit={submit}>
      <h1>{form.title}</h1>
      {form.description && <p className="text-muted">{form.description}</p>}
      {error && (
        <div className="alert alert-danger" role="alert">
          {error}
        </div>
      )}
      <CustomFormQuestions
        questions={form.questions}
        answers={answers}
        onAnswerChange={(question, answer) => updateAnswer(question, answer)}
      />
      <button type="submit" className="btn btn-primary" disabled={submitting}>
        {submitting ? "Submitting..." : "Submit"}
      </button>
      <p className="small text-muted mt-3">
        This site is protected by reCAPTCHA and the Google Privacy Policy and
        Terms of Service.
      </p>
    </form>
  );
}
