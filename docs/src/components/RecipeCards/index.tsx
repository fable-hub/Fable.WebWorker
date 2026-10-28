import React from 'react';
import Link from '@docusaurus/Link';
import {recipes} from './recipes';
import styles from './styles.module.css';

/** The grid of recipe cards on the start page. */
export default function RecipeCards() {
  return (
    <ul className={styles.grid}>
      {recipes.map((recipe, index) => (
        <li key={recipe.slug} className={styles.card}>
          <Link to={`/recipes/${recipe.slug}`} className={styles.link}>
            <span className={styles.number}>{index + 1}</span>
            <span className={styles.title}>{recipe.title}</span>
            <span className={styles.summary}>{recipe.summary}</span>
          </Link>
        </li>
      ))}
    </ul>
  );
}
