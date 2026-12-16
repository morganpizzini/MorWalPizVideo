import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import {
  AnswerType,
  QuestionType,
  type AnyQuestion,
} from "@morwalpizvideo/models";
import {
  CustomFormQuestions,
  emptyFormAnswer,
} from "@morwalpiz/layout";

const questions: AnyQuestion[] = [
  {
    questionId: "open",
    questionText: "Long answer",
    questionType: QuestionType.Open,
    isRequired: true,
    order: 6,
  },
  {
    questionId: "text",
    questionText: "Short answer",
    questionType: QuestionType.TextInput,
    isRequired: false,
    order: 5,
  },
  {
    questionId: "number",
    questionText: "Amount",
    questionType: QuestionType.Number,
    isRequired: false,
    order: 7,
  },
  {
    questionId: "multiple",
    questionText: "Choose several",
    questionType: QuestionType.MultipleChoice,
    isRequired: false,
    order: 4,
    options: [{ optionId: "a", optionText: "Option A", order: 1 }],
  },
  {
    questionId: "single",
    questionText: "Choose one",
    questionType: QuestionType.SingleChoice,
    isRequired: false,
    order: 3,
    options: [{ optionId: "b", optionText: "Option B", order: 1 }],
  },
  {
    questionId: "boolean",
    questionText: "Confirm",
    questionType: QuestionType.Boolean,
    isRequired: false,
    order: 2,
  },
  {
    questionId: "email",
    questionText: "Email",
    questionType: QuestionType.Email,
    isRequired: false,
    order: 1,
  },
];

describe("reusable custom-form questions", () => {
  it("renders all supported controls in configured order", () => {
    const markup = renderToStaticMarkup(
      <CustomFormQuestions
        questions={questions}
        answers={{}}
        onAnswerChange={() => undefined}
      />,
    );

    expect(markup.indexOf("Email")).toBeLessThan(markup.indexOf("Confirm"));
    expect(markup.indexOf("Confirm")).toBeLessThan(markup.indexOf("Choose one"));
    expect(markup.indexOf("Choose one")).toBeLessThan(
      markup.indexOf("Choose several"),
    );
    expect(markup.indexOf("Choose several")).toBeLessThan(
      markup.indexOf("Short answer"),
    );
    expect(markup.indexOf("Short answer")).toBeLessThan(
      markup.indexOf("Long answer"),
    );
    expect(markup).toContain("<textarea");
    expect(markup).toContain('type="text"');
    expect(markup).toContain('type="radio"');
    expect(markup).toContain('type="checkbox"');
    expect(markup).toContain('type="email"');
    expect(markup).toContain('type="number"');
    expect(markup).toContain('step="any"');
    expect(markup).toContain("Option A");
    expect(markup).toContain("Option B");
    expect(markup).toContain("text-danger");
  });

  it("creates correctly typed empty answers for all supported questions", () => {
    expect(questions.map((question) => emptyFormAnswer(question).answerType)).toEqual([
      AnswerType.Open,
      AnswerType.Open,
      AnswerType.Open,
      AnswerType.MultipleChoice,
      AnswerType.SingleChoice,
      AnswerType.Boolean,
      AnswerType.Email,
    ]);
  });
});
